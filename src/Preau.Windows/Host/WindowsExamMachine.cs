using System.Security.Principal;
using Microsoft.Win32.SafeHandles;
using Preau.Core;
using Preau.Core.Aids;
using Preau.Core.Changes;
using Preau.Core.Copies;
using Preau.Core.LibreOffice;
using Preau.Core.Locking;
using Preau.Core.Sessions;
using Preau.Core.Settings;
using Preau.Core.Storage;
using Preau.Windows.Accounts;
using Preau.Windows.Filter;
using Preau.Windows.Install;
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
    private readonly ElevationBlock _elevation;
    private readonly UserTrafficBlock _traffic;
    private readonly Func<AidCatalog> _catalog;
    private readonly Action<ExamMode> _onModeApplied;
    private readonly Action<string> _log;
    private readonly Lock _filterLock = new();
    private ProgramRules? _rules;
    private IReadOnlyList<int> _withWindow = [];
    private long _lastLaunch;
    private SafeAccessTokenHandle? _pupil;
    private bool _isPupilRefused;
    private bool _isDisposed;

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
        _elevation = new ElevationBlock(journal);
        _traffic = new UserTrafficBlock(installation.AccountSid);
    }

    public ExamSession? FindSession()
    {
        IReadOnlyList<UserSession> sessions = WindowsSessions.List();
        return sessions.FirstOrDefault(s => s.Sid == _installation.AccountSid) is { } session
            ? new ExamSession(
                session.Id, $"{session.Id}-{session.LogonTime}", session.IsInFront, sessions.Any(s => s.IsInFront && s.IsAdministrator))
            : null;
    }

    public bool Isolate()
    {
        _elevation.Apply();
        return _adapters.Cut().Count == 0;
    }

    public void Release()
    {
        _elevation.Release();
        _adapters.Restore();
    }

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
        SetShortcuts(mode);
        ResetDesktopSettings(); // À la première ouverture du compte, Windows remet les siens, comme la case « Rechercher ».
        try
        {
            ApplyFilter(mode);
            if (!Volatile.Read(ref _isDisposed))
            {
                _onModeApplied(mode);
            }
        }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            // Le contrôle continue : Préau ferme lui-même les logiciels interdits.
            _log($"Filtre non appliqué : {e.Message}");
        }
    });

    /// <summary>LibreOffice et les logiciels du mode, rien d'autre : le Bureau commun, avec ceux de tout le PC, est fermé au compte.</summary>
    private void SetShortcuts(ExamMode mode)
    {
        Aid[] programs = [.. _catalog().All.Where(a => a.Kind == AidKind.Program)];
        IEnumerable<(string Name, string Description, string? Program)> shortcuts =
        [
            .. programs.Where(a => !mode.Allows(a.Id)).Select(a => (a.Name, a.Description, (string?)null)),
            .. programs.Where(a => mode.Allows(a.Id)).Select(a => (a.Name, a.Description, HealthChecker.FindProgram(a.Paths))),
            ("LibreOffice", "Écrire", OfficeInstallation.Find()?.Soffice),
        ];
        foreach ((string name, string description, string? program) in shortcuts)
        {
            try
            {
                OpenWorkFolder().SetShortcut(name, program is null ? null : Shortcuts.Build(program, description));
            }
            catch (Exception e) when (e is not OutOfMemoryException)
            {
                _log($"Raccourci « {name} » : {e.Message}"); // Le logiciel reste dans le menu Démarrer.
            }
        }
    }

    /// <summary>Pose le filtre d'un mode et renvoie ses règles.</summary>
    public FilterPolicy ApplyFilter(ExamMode mode)
    {
        FilterPolicy policy = BuildPolicy(mode);
        lock (_filterLock)
        {
            if (Volatile.Read(ref _isDisposed))
            {
                return policy; // Le retrait a commencé : plus rien ne doit être écrit dans Windows.
            }

            Volatile.Write(ref _rules, CreateRules(policy));
            SoftwareFilter.Apply(policy, _journal);
        }

        return policy;
    }

    public static ProgramRules CreateRules(FilterPolicy policy) => new(
        policy,
        Environment.GetFolderPath(Environment.SpecialFolder.Windows),
        [Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86)]);

    public IReadOnlyList<string> CloseForbidden(ExamSession session) =>
        Volatile.Read(ref _rules) is { } rules
            ? SessionPrograms.CloseForbidden(session.Id, _installation.AccountSid, rules, Volatile.Read(ref _withWindow))
            : [];

    /// <summary>
    /// Les programmes qui montrent une fenêtre à l'élève. Un service ne voit pas l'écran : ce sont les écrans de Préau,
    /// ouverts dans la session, qui le disent.
    /// </summary>
    public void NoteWindows(IReadOnlyList<int> processes) => Volatile.Write(ref _withWindow, processes);

    /// <summary>Le travail lancé par <see cref="ClosePrepared"/>. Le retrait l'attend, un simple arrêt du service non.</summary>
    public Task Closing { get; private set; } = Task.CompletedTask;

    /// <summary>En arrière-plan : la première fois, un disque bien rempli demande quelques minutes.</summary>
    public void ClosePrepared()
    {
        if (Closing.IsCompleted)
        {
            Closing = Task.Run(() =>
            {
                try
                {
                    ClosedPlaces.RunQuietly(ClosePlaces);
                }
                catch (Exception e) when (e is not OutOfMemoryException)
                {
                    _log($"Fichiers préparés : {e.Message}");
                }
            });
        }
    }

    private void ClosePlaces()
    {
        string sid = _installation.AccountSid;
        JsonStore<List<string>> store = new(_paths.Closed, PreauJsonContext.Default.ListString);
        List<string> done = store.Read() ?? []; // Ceux qui ont été fermés jusqu'au bout.
        foreach (string place in ClosedPlaces.List())
        {
            if (Volatile.Read(ref _isDisposed))
            {
                return;
            }

            try
            {
                if (done.Contains(place) && ClosedPlaces.IsClosed(sid, place))
                {
                    continue;
                }

                if (done.Remove(place))
                {
                    store.Write(done);
                }

                _journal.Record(new SystemChange { Kind = ChangeKind.ClosedPlace, Target = sid, Name = place });
                ClosedPlaces.Close(sid, place);
                done.Add(place);
                store.Write(done);
            }
            catch (Exception e) when (e is not OutOfMemoryException)
            {
                _log($"{place} reste ouvert au compte de contrôle : {e.Message}");
            }
        }
    }

    public void ResetDesktopSettings()
    {
        if (ExamProfile.Prepare(_installation.AccountSid) is { Count: > 0 } refused)
        {
            _log($"Réglages refusés par Windows : {string.Join(", ", refused)}");
        }
    }

    public WorkFolder OpenWorkFolder() => WorkFolder.OfAccount(Profile, _paths.BlankSheet, AsPupil);

    /// <summary>Un endroit du compte où l'élève ne va jamais, pour vérifier le trajet d'une copie.</summary>
    public WorkFolder OpenTrialFolder() => new(Path.Combine(Profile, "AppData", "Local", "Preau", "Essai"), _paths.BlankSheet) { AsOwner = AsPupil };

    private string Profile => ExamAccount.FindProfile(_installation.AccountSid)
        ?? throw new DirectoryNotFoundException("Le dossier du compte de contrôle est introuvable.");

    private void AsPupil(Action action)
    {
        if (OpenPupil() is { } token)
        {
            WindowsIdentity.RunImpersonated(token, action);
        }
        else
        {
            action();
        }
    }

    /// <returns>Null si Windows refuse. La copie de l'élève compte plus que cette précaution.</returns>
    private SafeAccessTokenHandle? OpenPupil()
    {
        try
        {
            return _pupil ??= AccountToken.Open(_installation.AccountName);
        }
        catch (System.ComponentModel.Win32Exception e)
        {
            if (!_isPupilRefused)
            {
                _isPupilRefused = true;
                _log($"Droits de l'élève non obtenus : {e.Message}");
            }

            return null;
        }
    }

    public void LogOff(ExamSession session) => WindowsSessions.LogOff(session.Id);

    public void Dispose()
    {
        lock (_filterLock)
        {
            _isDisposed = true;
        }

        Release();
        _traffic.Dispose();
        _pupil?.Dispose();
    }

    private FilterPolicy BuildPolicy(ExamMode mode) =>
        FilterPolicy.Build(_installation.AccountSid, SoftwareList.Load(_paths.Software), _catalog(), mode.Aids);
}
