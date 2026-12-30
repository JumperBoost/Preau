using Microsoft.Win32;
using Preau.Core;
using Preau.Core.Aids;
using Preau.Core.Changes;
using Preau.Core.Checks;
using Preau.Core.Copies;
using Preau.Core.LibreOffice;
using Preau.Core.Link;
using Preau.Core.Sessions;
using Preau.Core.Settings;
using Preau.Core.Storage;
using Preau.Windows.Accounts;
using Preau.Windows.Link;
using Preau.Windows.Registry;

namespace Preau.Windows.Host;

/// <summary>Tout ce que fait le service, de son démarrage à son arrêt.</summary>
public sealed class PreauHost : IDisposable
{
    public const string ServiceName = "Preau";

    private static readonly TimeSpan TickInterval = TimeSpan.FromSeconds(2);
    private static readonly TimeSpan FirstCheck = TimeSpan.FromMinutes(1);
    private static readonly TimeSpan CheckInterval = TimeSpan.FromHours(20);

    private readonly PreauPaths _paths;
    private readonly ServiceLog _log;
    private readonly JsonStore<PreauSettings> _settingsStore;
    private readonly JsonStore<Installation> _installationStore;
    private readonly JsonStore<HealthReport> _reportStore;
    private readonly CancellationTokenSource _stop = new();
    private readonly AutoResetEvent _wake = new(false);
    private readonly Lock _maintenance = new();
    private readonly List<Task> _tasks = [];

    private Installation? _installation;
    private WindowsExamMachine? _machine;
    private ExamController? _controller;
    private volatile PreauSettings _settings = new();

    public PreauHost(PreauPaths paths)
    {
        _paths = paths;
        DataFolders.Ensure(paths);
        _log = new ServiceLog(paths.Log);
        _settingsStore = new JsonStore<PreauSettings>(paths.Settings, PreauJsonContext.Default.PreauSettings);
        _installationStore = new JsonStore<Installation>(paths.Installation, PreauJsonContext.Default.Installation);
        _reportStore = new JsonStore<HealthReport>(paths.Report, PreauJsonContext.Default.HealthReport);
    }

    public void Start()
    {
        _log.Write($"Préau {HealthChecker.PreauVersion} démarre, Windows {HealthChecker.ReadWindowsVersion()}");
        LoadSettings();
        _installation = _installationStore.Read();
        if (_installation is not null)
        {
            StartWatching(_installation);
        }

        _tasks.Add(new LinkServer(HandleAsync, _log.Write).RunAsync(_stop.Token));
        _tasks.Add(Task.Run(Watch));
        _tasks.Add(MaintainAsync());
    }

    /// <summary>Une session vient de s'ouvrir, de se fermer ou de passer devant : inutile d'attendre le prochain passage.</summary>
    public void OnSessionChange() => _wake.Set();

    public void Dispose()
    {
        _stop.Cancel();
        _wake.Set();
        try
        {
            Task.WaitAll([.. _tasks], TimeSpan.FromSeconds(10));
        }
        catch (AggregateException)
        {
            // Des tâches interrompues, c'est ce qu'on demande.
        }

        _machine?.Dispose();
        _log.Write("Préau s'arrête.");
        _stop.Dispose();
        _wake.Dispose();
    }

    private void Watch()
    {
        while (!_stop.IsCancellationRequested)
        {
            try
            {
                _controller?.Tick();
            }
            catch (Exception e) when (e is not OutOfMemoryException)
            {
                _log.Write($"Surveillance : {e.Message}");
            }

            _wake.WaitOne(TickInterval);
        }
    }

    private void StartWatching(Installation installation)
    {
        ChangeJournal journal = new(_paths.Journal);
        WindowsExamMachine machine = new(_paths, installation, journal, () => Catalog, RememberMode, _log.Write);
        _machine = machine;
        _controller = new ExamController(
            machine,
            new CopyVault(_paths.Copies),
            new JsonStore<SessionState>(_paths.Session, PreauJsonContext.Default.SessionState),
            () => _settings,
            TimeProvider.System,
            _log.Write);

        // Le filtre est posé avant tout contrôle, sur le dernier mode utilisé.
        machine.ApplyMode(_settings.FindMode(installation.LastModeId) ?? _settings.Modes[0]);
    }

    private AidCatalog Catalog => AidCatalog.LoadBuiltin().With(_settings.CustomAids);

    private void RememberMode(ExamMode mode)
    {
        if (_installation is { } installation && installation.LastModeId != mode.Id)
        {
            _installation = installation with { LastModeId = mode.Id };
            _installationStore.Write(_installation);
        }
    }

    private void LoadSettings()
    {
        PreauSettings settings = _settingsStore.Read() ?? new PreauSettings();
        IReadOnlyList<string> problems = settings.Validate(AidCatalog.LoadBuiltin());
        foreach (string problem in problems)
        {
            _log.Write($"Réglages : {problem}");
        }

        // Des réglages impossibles ne doivent pas empêcher un contrôle : ceux d'avant, ou ceux d'origine, restent en place.
        if (problems.Count == 0)
        {
            _settings = settings;
        }
    }

    private async Task MaintainAsync()
    {
        try
        {
            await Task.Delay(FirstCheck, _stop.Token).ConfigureAwait(false);
            while (true)
            {
                string windows = HealthChecker.ReadWindowsVersion();
                HealthReport? last = _reportStore.Read();
                if (last is null || last.WindowsVersion != windows || DateTimeOffset.Now - last.Time > CheckInterval)
                {
                    Check();
                }

                await Task.Delay(TimeSpan.FromMinutes(30), _stop.Token).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException)
        {
            // Le service s'arrête.
        }
    }

    /// <summary>Prépare LibreOffice et vérifie chaque mode. Jamais pendant un contrôle.</summary>
    private HealthReport? Check()
    {
        lock (_maintenance)
        {
            if (_installation is not { } installation || _machine is not { } machine || !IsIdle)
            {
                return _reportStore.Read();
            }

            try
            {
                BuildProfiles(installation);
                HealthReport report = HealthChecker.Run(_paths, installation.AccountName, _settings, Catalog, mode =>
                    IsIdle ? machine.ApplyFilter(mode) : throw new OperationCanceledException("un contrôle a commencé."));
                _reportStore.Write(report);
                RestoreFilter(machine);
                _log.Write(report.IsReady ? "Vérification : tout est prêt." : $"Vérification :\r\n{report.ToText()}");
                return report;
            }
            catch (Exception e) when (e is not OutOfMemoryException)
            {
                _log.Write($"Vérification interrompue : {e.Message}");
                RestoreFilter(machine);
                return null;
            }
        }
    }

    private bool IsIdle => _controller?.Status.Phase == ExamPhase.Idle;

    /// <summary>La vérification a essayé tous les modes : le filtre revient sur le dernier utilisé.</summary>
    private void RestoreFilter(WindowsExamMachine machine)
    {
        if (IsIdle)
        {
            machine.ApplyMode(_settings.FindMode(_installation?.LastModeId) ?? _settings.Modes[0]);
        }
    }

    private void BuildProfiles(Installation installation)
    {
        if (OfficeInstallation.Find() is not { } office || ExamAccount.FindProfile(installation.AccountSid) is not { } profile)
        {
            return;
        }

        ProfileBuilder builder = new(office, _paths.Profiles, _paths.Extensions, Path.Combine(profile, "Desktop"));
        foreach (ExamMode mode in _settings.Modes)
        {
            try
            {
                if (builder.Build(mode, Catalog))
                {
                    _log.Write($"LibreOffice est prêt pour le mode {mode.Name}.");
                }
            }
            catch (Exception e) when (e is IOException or InvalidOperationException or TimeoutException or InvalidDataException)
            {
                _log.Write($"LibreOffice, mode {mode.Name} : {e.Message}");
            }
        }
    }

    private async Task<Reply> HandleAsync(Request request, Caller caller)
    {
        bool isExam = _installation is not null && caller.Sid == _installation.AccountSid;
        bool allowed = request.Kind switch
        {
            RequestKind.Status => true,
            RequestKind.Start or RequestKind.Save or RequestKind.Delivered or RequestKind.Close => isExam,
            _ => caller.IsAdministrator,
        };
        if (!allowed)
        {
            return Reply.Failure("Ce compte n'a pas le droit de faire ça.");
        }

        return request.Kind switch
        {
            RequestKind.Status => Describe(),
            RequestKind.Start => Exam(c => c.Start(request.ModeId ?? "", request.Start)),
            RequestKind.Save => Exam(c => c.SaveNow(), "La copie n'a pas pu être enregistrée."),
            RequestKind.Delivered => Exam(c => c.MarkDelivered()),
            RequestKind.Close => Exam(c => c.Close(), "La copie n'a pas pu être gardée. La session reste ouverte."),
            RequestKind.CreateAccount => await Task.Run(() => CreateAccount(request.Password)).ConfigureAwait(false),
            RequestKind.ReloadSettings => Reload(),
            RequestKind.Check => await Task.Run(() => new Reply { Ok = true, Report = Check() }).ConfigureAwait(false),
            RequestKind.Undo => await Task.Run(Undo).ConfigureAwait(false),
            _ => Reply.Failure("Demande inconnue."),
        };
    }

    private Reply Describe() => new()
    {
        Ok = true,
        Installed = _installation is not null,
        AccountName = _installation?.AccountName,
        Exam = _controller?.Status,
        Report = _reportStore.Read(),
    };

    private Reply Exam(Action<ExamController> action) => Exam(c =>
    {
        action(c);
        return true;
    }, "");

    private Reply Exam(Func<ExamController, bool> action, string failure) =>
        _controller is not { } controller ? Reply.Failure("Le compte de contrôle n'existe pas encore.")
        : action(controller) ? new Reply { Ok = true, Installed = true, Exam = controller.Status }
        : new Reply { Ok = false, Message = failure, Exam = controller.Status };

    private Reply Reload()
    {
        LoadSettings();
        _tasks.Add(Task.Run(Check));
        return Describe();
    }

    private Reply CreateAccount(string? password)
    {
        lock (_maintenance)
        {
            if (_installation is not null)
            {
                return Describe();
            }

            string name = _settings.AccountName;
            ChangeJournal journal = new(_paths.Journal);
            string sid = ExamAccount.Create(name, "Réservé aux contrôles, géré par Préau", journal, string.IsNullOrEmpty(password) ? null : password);

            // Noté tout de suite : si la suite échoue, le retrait saura quel compte supprimer.
            Installation installation = new() { AccountName = name, AccountSid = sid };
            _installationStore.Write(installation);
            _installation = installation;
            if (ExamProfile.Prepare(sid) is { Count: > 0 } refused)
            {
                _log.Write($"Réglages refusés par Windows : {string.Join(", ", refused)}");
            }

            // Sans cela, la première ouverture montre une minute d'accueil et des questions sur la vie privée.
            RegistryEditor registry = new(journal);
            registry.Set(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\System", "EnableFirstLogonAnimation", 0, RegistryValueKind.DWord);
            registry.Set(@"SOFTWARE\Policies\Microsoft\Windows\OOBE", "DisablePrivacyExperience", 1, RegistryValueKind.DWord);
            _log.Write($"Compte « {name} » créé.");
            StartWatching(installation);
        }

        _tasks.Add(Task.Run(Check));
        return Describe();
    }

    /// <summary>Remet Windows comme avant. Chaque étape est essayée même si une autre échoue.</summary>
    private Reply Undo()
    {
        lock (_maintenance)
        {
            _controller = null;
            List<UndoResult> results = [];
            ChangeJournal journal = new(_paths.Journal);
            SystemReverter reverter = new();
            results.Add(Try(UndoStep.Internet, () =>
            {
                _machine?.Dispose();
                _machine = null;
                return null;
            }));
            results.Add(Try(UndoStep.Software, () => Explain(journal.Revert(reverter, c => c.Kind != ChangeKind.Account))));
            results.Add(Try(UndoStep.Account, () => Explain(journal.Revert(reverter, c => c.Kind == ChangeKind.Account))));
            if (results.All(r => r.Failure is null))
            {
                File.Delete(_paths.Installation);
                File.Delete(_paths.Installation + ".bak");
                _installation = null;
                _log.Write("Windows est revenu comme avant.");
            }

            return new Reply { Ok = results.All(r => r.Failure is null), Undone = results };
        }
    }

    private UndoResult Try(UndoStep step, Func<string?> action)
    {
        string? failure;
        try
        {
            failure = action();
        }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            failure = e.Message;
        }

        if (failure is not null)
        {
            _log.Write($"Retrait, {step} : {failure}");
        }

        return new UndoResult(step, failure);
    }

    private static string? Explain(IReadOnlyList<RevertFailure> failures) =>
        failures.Count == 0 ? null : string.Join("\r\n", failures.Select(f => $"{f.Change.Kind} {f.Change.Target} {f.Change.Name} : {f.Reason}"));
}
