using Preau.Core;
using Preau.Core.Aids;
using Preau.Core.Changes;
using Preau.Core.Copies;
using Preau.Core.Locking;
using Preau.Core.Sessions;
using Preau.Core.Settings;
using Preau.Windows.Accounts;
using Preau.Windows.Filter;
using Preau.Windows.Network;
using Preau.Windows.Sessions;

namespace Preau.Windows.Host;

/// <summary>Ce que le contrôleur demande, traduit pour Windows.</summary>
internal sealed class WindowsExamMachine : IExamMachine, IDisposable
{
    private readonly PreauPaths _paths;
    private readonly Installation _installation;
    private readonly ChangeJournal _journal;
    private readonly NetworkAdapters _adapters;
    private readonly UserTrafficBlock _traffic;
    private readonly Func<AidCatalog> _catalog;
    private readonly Action<ExamMode> _onModeApplied;
    private readonly Action<string> _log;
    private readonly Lock _filterLock = new();
    private ProgramRules? _rules;
    private long _lastLaunch;

    public WindowsExamMachine(
        PreauPaths paths, Installation installation, ChangeJournal journal, Func<AidCatalog> catalog, Action<ExamMode> onModeApplied, Action<string> log)
    {
        _paths = paths;
        _installation = installation;
        _journal = journal;
        _catalog = catalog;
        _onModeApplied = onModeApplied;
        _log = log;
        _adapters = new NetworkAdapters(paths.Network);
        _traffic = new UserTrafficBlock(installation.AccountSid);
    }

    public ExamSession? FindSession() => WindowsSessions.Find(_installation.AccountSid) is { } session
        ? new ExamSession(session.Id, $"{session.Id}-{session.LogonTime}", session.IsInFront)
        : null;

    public bool CutNetwork()
    {
        IReadOnlyList<string> refused = _adapters.Cut();
        return refused.Count == 0;
    }

    public void RestoreNetwork() => _adapters.Restore();

    public void ShowApp(ExamSession session)
    {
        // Laisse le temps au programme d'apparaître avant de le relancer.
        if (Environment.TickCount64 - _lastLaunch < 5000 || SessionPrograms.IsRunning(session.Id, _paths.App))
        {
            return;
        }

        _lastLaunch = Environment.TickCount64;
        WindowsSessions.Launch(session.Id, _paths.App, "--controle");
    }

    public void ApplyMode(ExamMode mode) => Task.Run(() =>
    {
        try
        {
            ApplyFilter(mode);
            _onModeApplied(mode);
        }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            // Le contrôle continue : Préau ferme lui-même les logiciels interdits.
            _log($"Filtre non appliqué : {e.Message}");
        }
    });

    /// <summary>Pose le filtre d'un mode et renvoie ses règles.</summary>
    public FilterPolicy ApplyFilter(ExamMode mode)
    {
        FilterPolicy policy = BuildPolicy(mode);
        lock (_filterLock)
        {
            Volatile.Write(ref _rules, CreateRules(policy));
            SoftwareFilter.Apply(policy, _journal);
        }

        return policy;
    }

    public static ProgramRules CreateRules(FilterPolicy policy) => new(
        policy,
        Environment.GetFolderPath(Environment.SpecialFolder.Windows),
        [Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86)]);

    public string? CloseForbidden(ExamSession session) =>
        Volatile.Read(ref _rules) is { } rules ? SessionPrograms.CloseForbidden(session.Id, rules) : null;

    public WorkFolder OpenWorkFolder()
    {
        string profile = ExamAccount.FindProfile(_installation.AccountSid)
            ?? throw new DirectoryNotFoundException("Le dossier du compte de contrôle est introuvable.");
        return new WorkFolder(
            Path.Combine(profile, "Desktop"),
            _paths.BlankSheet,
            new ExtraFolder(Path.Combine(profile, "Documents"), "Documents"),
            new ExtraFolder(Path.Combine(profile, "Downloads"), "Téléchargements"),
            new ExtraFolder(Path.Combine(profile, "Pictures"), "Images"));
    }

    public void LogOff(ExamSession session) => WindowsSessions.LogOff(session.Id);

    public void Dispose()
    {
        _adapters.Restore();
        _traffic.Dispose();
    }

    private FilterPolicy BuildPolicy(ExamMode mode) =>
        FilterPolicy.Build(_installation.AccountSid, LoadSoftware(_paths), _catalog(), mode.Aids);

    /// <summary>La liste reçue par mise à jour si elle est plus récente, sinon celle du programme.</summary>
    internal static SoftwareList LoadSoftware(PreauPaths paths)
    {
        SoftwareList builtin = SoftwareList.LoadBuiltin();
        try
        {
            using FileStream stream = File.OpenRead(paths.Software);
            SoftwareList received = SoftwareList.Read(stream);
            return received.Version > builtin.Version ? received : builtin;
        }
        catch (Exception e) when (e is IOException or InvalidDataException or System.Text.Json.JsonException)
        {
            return builtin;
        }
    }
}
