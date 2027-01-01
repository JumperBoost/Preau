using System.Diagnostics;
using Microsoft.Win32;
using Preau.Core;
using Preau.Core.Aids;
using Preau.Core.Changes;
using Preau.Core.Checks;
using Preau.Core.Copies;
using Preau.Core.LibreOffice;
using Preau.Core.Link;
using Preau.Core.Locking;
using Preau.Core.Sessions;
using Preau.Core.Settings;
using Preau.Core.Storage;
using Preau.Core.Updates;
using Preau.Windows.Accounts;
using Preau.Windows.Install;
using Preau.Windows.Link;
using Preau.Windows.Registry;
using Preau.Windows.Sessions;

namespace Preau.Windows.Host;

/// <summary>Tout ce que fait le service, de son démarrage à son arrêt.</summary>
public sealed class PreauHost : IDisposable
{
    public const string ServiceName = "Preau";

    /// <summary>Montre un problème dans la session de la personne qui utilise le PC.</summary>
    public const string NoticeArgument = "--avis";

    /// <summary>Suivi d'une adresse : l'ouvre dans le navigateur, sans rien montrer d'autre.</summary>
    public const string PageArgument = "--page";

    private static readonly TimeSpan TickInterval = TimeSpan.FromSeconds(2);
    private static readonly TimeSpan CheckPause = TimeSpan.FromMinutes(1);
    private static readonly TimeSpan UndoPatience = TimeSpan.FromMinutes(10);
    private static readonly TimeSpan ExpectationDelay = TimeSpan.FromMinutes(10);

    private static readonly int[] AccountPictureSizes = [32, 40, 48, 64, 96, 192, 208, 240, 424, 448, 1080];

    private readonly PreauPaths _paths;
    private readonly ServiceLog _log;
    private readonly JsonStore<PreauSettings> _settingsStore;
    private readonly JsonStore<Installation> _installationStore;
    private readonly JsonStore<HealthReport> _reportStore;
    private readonly JsonStore<UpdateStatus> _updateStore;
    private readonly SemaphoreSlim _updating = new(1);
    private readonly SemaphoreSlim _checkAsked = new(0);
    private readonly CancellationTokenSource _stop = new();
    private readonly KitInstaller _kit;
    private readonly CopyLibrary _copies;
    private readonly AutoResetEvent _wake = new(false);
    private readonly Lock _maintenance = new();
    private readonly List<Task> _tasks = [];

    private Installation? _installation;
    private WindowsExamMachine? _machine;
    private ExamController? _controller;
    private AccountVisibility? _visibility;
    private volatile ProblemNotice? _notice;
    private uint? _explainedTo;

    /// <summary>Les avis déjà posés. Personne ne travaille dedans : la mise à jour ne les attend pas, elle les ferme.</summary>
    private readonly HashSet<int> _shownNotices = [];
    private long _checked;
    private DateTimeOffset _undone;
    private Task _closing = Task.CompletedTask;
    private volatile PreauSettings _settings = new();
    private volatile Expected? _expected;

    /// <summary>Qui a demandé à passer en contrôle. L'écran « Qui passe le contrôle ? » propose son nom d'abord.</summary>
    private sealed record Expected(string StudentId, DateTimeOffset Time);

    public PreauHost(PreauPaths paths)
    {
        _paths = paths;
        DataFolders.SetAsideForeign(paths);
        _installationStore = new JsonStore<Installation>(paths.Installation, PreauJsonContext.Default.Installation);
        _installation = _installationStore.Read();
        DataFolders.Ensure(paths);
        _copies = new CopyLibrary(paths, TimeProvider.System, DataFolders.Inherit);
        _log = new ServiceLog(paths.Log);
        _settingsStore = new JsonStore<PreauSettings>(paths.Settings, PreauJsonContext.Default.PreauSettings);
        _reportStore = new JsonStore<HealthReport>(paths.Report, PreauJsonContext.Default.HealthReport);
        _updateStore = new JsonStore<UpdateStatus>(paths.Update, PreauJsonContext.Default.UpdateStatus);
        _kit = new KitInstaller(paths, () => Catalog, () => _checkAsked.Release(), _log.Write, _stop.Token);
    }

    public void Start()
    {
        _log.Write($"Préau {HealthChecker.PreauVersion} démarre, Windows {HealthChecker.ReadWindowsVersion()}");
        UpgradeData();
        LoadSettings();
        RepairAccount();
        EnsureWatching(StartWatching);

        _tasks.Add(new LinkServer(HandleAsync, _log.Write).RunAsync(_stop.Token));
        _tasks.Add(Task.Run(Watch));
        _tasks.Add(MaintainAsync());
        _tasks.Add(Task.Run(UpdateAsync));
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
        _updating.Dispose();
        _kit.Dispose();
        _checkAsked.Dispose();
        _wake.Dispose();
    }

    private void Watch()
    {
        while (!_stop.IsCancellationRequested)
        {
            try
            {
                _controller?.Tick();
                _visibility?.Apply(_settings.HideAccount, isOpen: !IsIdle);
                ShowNotice();
                ExplainInternet();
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
        AccountVisibility visibility = new(installation.AccountName, journal);
        WindowsExamMachine machine = new(_paths, installation, journal, () => Catalog, RememberMode, _log.Write);
        ExamController controller = new(
            machine,
            _copies,
            new SessionStore(_paths.Sessions),
            () => _settings,
            TimeProvider.System,
            _log.Write);

        (_machine, _visibility, _controller) = (machine, visibility, controller);
        machine.ClosePrepared();

        // Le filtre est posé avant tout contrôle, sur le dernier mode utilisé.
        machine.ApplyMode(_settings.FindMode(installation.LastModeId) ?? _settings.Modes[0]);
    }

    private AidCatalog Catalog => AidCatalog.LoadBuiltin().With(_settings.CustomAids);

    private void RememberMode(ExamMode mode)
    {
        if (_installation is { } installation && installation.LastModeId != mode.Id)
        {
            Remember(installation with { LastModeId = mode.Id });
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
        if (problems.Count > 0)
        {
            return;
        }

        IReadOnlyList<Student> known = _settings.Students;
        _settings = settings;
        if (_controller is null || !settings.Students.SequenceEqual(known))
        {
            Try("Dossiers des élèves", () => DataFolders.EnsureStudents(_paths, settings.Students));
        }
    }

    /// <summary>Range ce que la version d'avant a laissé, avant que quoi que ce soit ne le lise.</summary>
    private void UpgradeData() => Try("Reprise de la version précédente", () =>
    {
        bool isUpgraded = DataUpgrade.Run(_paths, _log.Write);
        if (isUpgraded)
        {
            _log.Write("Les fichiers de la version précédente sont repris.");
        }

        if (isUpgraded || (_installation is not null && !File.Exists(_paths.Settings)))
        {
            LinkStudent(null);
        }
    });

    /// <summary>Relie le premier élève à son compte Windows, choisi à l'installation ou seul possible sur ce PC.</summary>
    /// <param name="sid">Vide si l'administrateur préfère le faire plus tard. Null s'il n'a pas répondu.</param>
    private void LinkStudent(string? sid)
    {
        if (sid is "")
        {
            return;
        }

        PreauSettings settings = _settingsStore.Read() ?? _settings;
        if (settings.ActiveStudents is [{ AccountSid: null } student] && (sid ?? WindowsAccounts.FindOnlyStudent(WindowsAccounts.List(_installation?.AccountSid))?.Sid) is { } found)
        {
            _settingsStore.Write(settings with { Students = [.. settings.Students.Select(s => s == student ? s with { AccountSid = found } : s)] });
        }
    }

    private void Try(string what, Action action)
    {
        try
        {
            action();
        }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            _log.Write($"{what} : {e.Message}");
        }
    }

    /// <summary>Vérifie une fois par jour, après une mise à jour de Windows ou de Préau, et dès qu'un mode change.</summary>
    private Task MaintainAsync() => RepeatAsync(async () =>
    {
        HealthReport? last = _reportStore.Read();
        long asked = Environment.TickCount64;
        bool isAsked = await _checkAsked.WaitAsync(CheckPause, _stop.Token).ConfigureAwait(false);
        if (isAsked)
        {
            // Plusieurs cases cochées ou plusieurs installations de suite ne demandent qu'une vérification.
            while (await _checkAsked.WaitAsync(TimeSpan.FromSeconds(3), _stop.Token).ConfigureAwait(false) || _kit.IsBusy)
            {
            }
        }

        RepairAccount();
        EnsureWatching(FinishAccount);
        Try("Corbeille", () =>
        {
            if (_copies.EmptyTrash() is > 0 and int count)
            {
                _log.Write($"Copies effacées après {CopyLibrary.TrashDelay.Days} jours dans la corbeille : {count}");
            }
        });
        if (!IsIdle)
        {
            if (isAsked)
            {
                _checkAsked.Release(); // Ce sera fait après le contrôle.
                await Task.Delay(CheckPause, _stop.Token).ConfigureAwait(false);
            }

            return;
        }

        if (isAsked && Volatile.Read(ref _checked) > asked)
        {
            return; // Gestion ou l'installation vient de tout vérifier.
        }

        if (isAsked || last is null || last.IsOutdated(HealthChecker.ReadWindowsVersion(), HealthChecker.PreauVersion, DateTimeOffset.Now))
        {
            HealthReport? report = Check();
            _notice = report is null || isAsked ? null : ProblemNotice.From(report);
        }
    });

    /// <summary>Cherche dès le démarrage, puis une fois par jour, et installe dès que plus personne n'utilise Préau.</summary>
    private Task UpdateAsync() => RepeatAsync(async () =>
    {
        if (_settings.AutomaticUpdates)
        {
            UpdateStatus? status = _updateStore.Read();
            if (status?.IsSearchDue(DateTimeOffset.Now, Current) != false)
            {
                status = await FindUpdateAsync().ConfigureAwait(false);
            }

            InstallUpdate(status);
        }

        await Task.Delay(CheckPause, _stop.Token).ConfigureAwait(false);
    });

    private static Version Current => Version.Parse(HealthChecker.PreauVersion);

    private async Task RepeatAsync(Func<Task> action)
    {
        while (!_stop.IsCancellationRequested)
        {
            try
            {
                await action().ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (_stop.IsCancellationRequested)
            {
                return;
            }
            catch (Exception e) when (e is not OutOfMemoryException)
            {
                _log.Write($"Entretien : {e.Message}");
                await Task.Delay(CheckPause, CancellationToken.None).WaitAsync(_stop.Token).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
            }
        }
    }

    private async Task<UpdateStatus> FindUpdateAsync()
    {
        await _updating.WaitAsync(_stop.Token).ConfigureAwait(false);
        try
        {
            int software = SoftwareList.Load(_paths.Software).Version;
            using HttpClient http = new() { Timeout = TimeSpan.FromMinutes(10) };
            http.DefaultRequestHeaders.UserAgent.ParseAdd("Preau");
            UpdateStatus status = await new Updater(http, _paths, TrustedKeys.Current, TimeProvider.System)
                .RunAsync(Current, _stop.Token).ConfigureAwait(false);
            if (status.Problem is not null)
            {
                status = status with { Failures = (_updateStore.Read()?.Failures ?? 0) + 1 };
            }

            _updateStore.Write(status);
            _log.Write($"Mise à jour : {status.Problem ?? (status.Ready is { } ready ? $"{ready} est prête" : "rien de nouveau")}");
            if (SoftwareList.Load(_paths.Software).Version != software)
            {
                _checkAsked.Release();
            }

            return status;
        }
        finally
        {
            _updating.Release();
        }
    }

    /// <summary>
    /// Lance la nouvelle version, qui arrête ce service puis le relance. Attend tant que quelqu'un utilise Préau
    /// ou que la session de contrôle est ouverte.
    /// </summary>
    private void InstallUpdate(UpdateStatus status)
    {
        if (!status.IsInstallDue(Current) || !IsIdle || _kit.IsBusy || IsPreauInUse()
            || _installation is not { } installation || WindowsSessions.Find(installation.AccountSid) is not null)
        {
            return;
        }

        Remember(installation with { LastNotice = null }); // La nouvelle version vérifie tout, et redira ce qui est encore vrai.
        _updateStore.Write(status with { Tried = DateTimeOffset.Now });
        _log.Write($"Installation de la version {status.Ready}.");
        Process.Start(new ProcessStartInfo(_paths.UpdateInstaller, PreauInstaller.SilentArgument) { UseShellExecute = false })?.Dispose();
    }

    private bool IsPreauInUse()
    {
        lock (_shownNotices)
        {
            int[] open = [.. Process.GetProcessesByName("Preau").Select(p => p.Id)];
            _shownNotices.IntersectWith(open); // Windows peut redonner le numéro d'un avis fermé à une vraie fenêtre.
            return open.Length > _shownNotices.Count;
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
                Volatile.Write(ref _checked, Environment.TickCount64);
                BuildProfiles(installation);
                HealthReport report = HealthChecker.Run(_paths, installation.AccountName, _settings, Catalog, mode =>
                    IsIdle ? machine.ApplyFilter(mode) : throw new OperationCanceledException("un contrôle a commencé."), machine.OpenTrialFolder());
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

    /// <summary>Prévient dans la session habituelle, dès qu'il y en a une à l'écran. Jamais pendant un contrôle.</summary>
    private void ShowNotice()
    {
        if (_notice is not { } notice || _installation is not { } installation || !IsIdle)
        {
            return;
        }

        if (installation.LastNotice != notice.Title)
        {
            if (WindowsSessions.List().FirstOrDefault(s => s.IsInFront && s.Sid != installation.AccountSid) is not { } session)
            {
                return;
            }

            LaunchNotice(session);
            Remember(installation with { LastNotice = notice.Title });
        }

        _notice = null;
    }

    /// <summary>Pendant un contrôle, Internet reste coupé dans le compte habituel de l'élève : l'écran dit pourquoi, une fois.</summary>
    private void ExplainInternet()
    {
        UserSession? other = _controller?.Status is { Phase: ExamPhase.Working, InternetCut: true }
            ? WindowsSessions.List().FirstOrDefault(s => s.IsInFront && s.Sid != _installation?.AccountSid)
            : null;
        if (other is not null && other.Id != _explainedTo)
        {
            LaunchNotice(other);
        }

        _explainedTo = other?.Id;
    }

    private void LaunchNotice(UserSession session)
    {
        lock (_shownNotices)
        {
            _shownNotices.Add(WindowsSessions.Launch(session.Id, _paths.App, NoticeArgument));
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
            RequestKind.Status or RequestKind.ShowAccount or RequestKind.ReportCrash => true,
            RequestKind.SetPreferences or RequestKind.DeleteCopy or RequestKind.RestoreCopy or RequestKind.CopyDelivered =>
                caller.IsAdministrator || (!isExam && _settings.FindStudentOf(caller.Sid) is { } student && student.Id == request.StudentId),
            RequestKind.Start or RequestKind.Save or RequestKind.Delivered or RequestKind.Close or RequestKind.SetClock => isExam,
            _ => caller.IsAdministrator,
        };
        if (!allowed)
        {
            return Reply.Failure("Ce compte n'a pas le droit de faire ça.");
        }

        return request.Kind switch
        {
            RequestKind.Status => Describe(isExam ? request.Windows : null),
            RequestKind.ShowAccount => ShowAccount(request.StudentId),
            RequestKind.ReportCrash => NoteCrash(request.Crash),
            RequestKind.SetPreferences when _settings.FindStudent(request.StudentId) is { } student && request.Preferences is { } preferences =>
                SetPreferences(student, preferences),
            RequestKind.DeleteCopy => Copy(request, _copies.Delete),
            RequestKind.RestoreCopy => Copy(request, _copies.Restore),
            RequestKind.EraseCopy => Copy(request, _copies.Erase),
            RequestKind.CopyDelivered => Copy(request, NoteDelivered),
            RequestKind.Start => Exam(c =>
            {
                c.Start(request.StudentId ?? "", request.ModeId ?? "", request.Start);
                _expected = null;
            }),
            RequestKind.SetClock when request.ClockStart is { } start => Exam(c => c.SetClock(start)),
            RequestKind.Save => Exam(c => c.SaveNow(), "La copie n'a pas pu être enregistrée."),
            RequestKind.Delivered => Exam(c => c.MarkDelivered()),
            RequestKind.Close => Exam(c => c.Close(), "La copie n'a pas pu être gardée. La session reste ouverte."),
            RequestKind.CreateAccount => await Task.Run(() => CreateAccount(request.Password, request.StudentAccount)).ConfigureAwait(false),
            RequestKind.SetPassword => SetPassword(request.Password),
            RequestKind.ReloadSettings => Reload(),
            RequestKind.CheckSoon => CheckSoon(),
            RequestKind.Install => Install(request.AidId ?? ""),
            RequestKind.Check => await Task.Run(() => new Reply { Ok = true, Report = Check() }).ConfigureAwait(false),
            RequestKind.Update => new Reply { Ok = true, Update = await FindUpdateAsync().ConfigureAwait(false) },
            RequestKind.OpenPage when PageAddress.Check(request.Address, _paths.Help) is { } page => OpenPage(page),
            RequestKind.Undo => await Task.Run(() => Undo(request.Step)).ConfigureAwait(false),
            _ => Reply.Failure("Demande inconnue."),
        };
    }

    private Reply NoteCrash(string? crash)
    {
        const int limit = 4000; // Tout compte du PC peut l'écrire : le journal ne doit pas se remplir d'un coup.
        _log.Write($"Un écran de Préau s'est fermé sur une erreur :\r\n{(crash is { Length: > limit } ? crash[..limit] : crash)}");
        return Reply.Success;
    }

    /// <param name="windows">Les programmes qui montrent une fenêtre, quand la demande vient du compte de contrôle.</param>
    private Reply Describe(IReadOnlyList<int>? windows = null)
    {
        if (windows is not null)
        {
            _machine?.NoteWindows(windows);
        }

        return new Reply
        {
            Ok = true,
            Installed = _installation is not null,
            AccountName = _installation?.AccountName,
            AccountRecreated = _installation?.Recreated,
            Exam = _controller?.Status,
            ExpectedStudentId = _expected is { } expected && DateTimeOffset.Now - expected.Time < ExpectationDelay ? expected.StudentId : null,
            Report = _reportStore.Read(),
            Update = _updateStore.Read(),
            Installing = _kit.States,
        };
    }

    private Reply Install(string id) =>
        _controller is not null && !IsIdle ? Reply.Failure("Un contrôle est en cours, Internet est coupé. Recommencer après.")
        : _kit.Start(id) ? Describe()
        : Reply.Failure("Cette aide ne se télécharge pas.");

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
        PreauSettings previous = _settings;
        LoadSettings();
        if (!_settings.HasSameModes(previous))
        {
            _checkAsked.Release();
        }

        return Describe();
    }

    private Reply OpenPage(string page)
    {
        if (WindowsSessions.List().FirstOrDefault(s => s.IsInFront) is not { } session)
        {
            return Reply.Failure("Aucune session n'est à l'écran.");
        }

        WindowsSessions.Launch(session.Id, _paths.App, $"{PageArgument} \"{page}\"");
        return Reply.Success;
    }

    private Reply CheckSoon()
    {
        _checkAsked.Release();
        return Reply.Success;
    }

    private Reply SetPreferences(Student student, Preferences preferences)
    {
        new JsonStore<Preferences>(_paths.Preferences(student.Id), PreauJsonContext.Default.Preferences).Write(preferences);
        return Reply.Success;
    }

    /// <summary>Range une copie, jamais pendant un contrôle : ce pourrait être celle qui s'écrit.</summary>
    private Reply Copy(Request request, Action<string, string> action)
    {
        if (_controller is not null && !IsIdle)
        {
            return Reply.Failure("Un contrôle est en cours. Recommencer après.");
        }

        try
        {
            action(request.StudentId ?? "", request.CopyFolder ?? "");
            return Reply.Success;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException)
        {
            _log.Write($"Copie, {request.Kind} : {e.Message}");
            return Reply.Failure("La copie n'a pas bougé : un de ses fichiers est peut-être ouvert.");
        }
    }

    private void NoteDelivered(string studentId, string folder)
    {
        CopyVault vault = _copies.Of(studentId);
        if (vault.ReadRecord(folder) is { } record)
        {
            vault.WriteRecord(folder, record with { DeliveredToKey = true });
        }
    }

    private Reply ShowAccount(string? studentId)
    {
        if (_settings.FindStudent(studentId) is { } student)
        {
            _expected = new Expected(student.Id, DateTimeOffset.Now);
        }

        RepairAccount();
        if (_visibility is null)
        {
            return Reply.Failure("Le compte de contrôle n'existe pas encore.");
        }

        _visibility.ShowForAWhile();
        return Reply.Success;
    }

    private Reply SetPassword(string? password)
    {
        if (_installation is not { } installation)
        {
            return Reply.Failure("Le compte de contrôle n'existe pas encore.");
        }

        try
        {
            RepairAccount();
            ExamAccount.SetPassword(installation.AccountName, password);
            if (_installation is { Recreated: not null } repaired)
            {
                Remember(repaired with { Recreated = null });
            }

            return Reply.Success;
        }
        catch (System.ComponentModel.Win32Exception e)
        {
            return Reply.Failure(e.Message);
        }
    }

    private Reply CreateAccount(string? password, string? studentAccount)
    {
        lock (_maintenance)
        {
            if (_installation is { } known)
            {
                if (_controller is null)
                {
                    FinishAccount(known); // Le compte existe, mais la suite avait échoué.
                }

                return Describe();
            }

            SetUpAccount(new Installation { AccountName = _settings.AccountName, AccountSid = "" }, password);
            Try("Compte de l'élève", () => LinkStudent(studentAccount));
            LoadSettings();
        }

        return Describe();
    }

    /// <summary>
    /// Un administrateur peut supprimer le compte dans les Paramètres de Windows, et rien ne permet de l'en empêcher.
    /// Préau le refait alors tout seul, sans mot de passe. Les copies n'y étaient pas : elles sont toujours là.
    /// </summary>
    private void RepairAccount()
    {
        if (_installation is not { } known || !ExamAccount.IsGone(known))
        {
            return;
        }

        lock (_maintenance)
        {
            if (_installation is not { } installation || !ExamAccount.IsGone(installation))
            {
                return; // Une autre demande vient de le refaire.
            }

            _log.Write($"Le compte « {installation.AccountName} » a été supprimé.");
            (_controller, _visibility) = (null, null);
            ReleaseMachine();
            try
            {
                // Windows laisse parfois l'ancien dossier, et le nouveau compte n'aurait pas le bon.
                if (Revert(c => c.Kind is ChangeKind.Account or ChangeKind.ClosedPlace && c.Target == installation.AccountSid) is { } problem)
                {
                    _log.Write($"Ancien dossier du compte : {problem}");
                }

                SetUpAccount(installation with { Recreated = DateTimeOffset.Now }, password: null);
            }
            catch (Exception e) when (e is not OutOfMemoryException)
            {
                _log.Write($"Le compte n'a pas pu être refait : {e.Message}"); // Nouvel essai dans une minute.
            }
        }
    }

    private void SetUpAccount(Installation wanted, string? password)
    {
        string name = wanted.AccountName;
        ChangeJournal journal = new(_paths.Journal);
        string sid = ExamAccount.Create(name, "Réservé aux contrôles, géré par Préau", journal, string.IsNullOrEmpty(password) ? null : password);

        // Noté tout de suite : si la suite échoue, le retrait saura quel compte supprimer.
        Installation installation = wanted with { AccountSid = sid };
        Remember(installation);
        _log.Write($"Compte « {name} » créé.");
        FinishAccount(installation);
    }

    /// <summary>Tout ce qui suit la création du compte. Peut être refait sans danger.</summary>
    private void FinishAccount(Installation installation)
    {
        string sid = installation.AccountSid;
        ChangeJournal journal = new(_paths.Journal);
        if (ExamProfile.Prepare(sid) is { Count: > 0 } refused)
        {
            _log.Write($"Réglages refusés par Windows : {string.Join(", ", refused)}");
        }

        // Sans cela, la première ouverture montre une minute d'accueil et des questions sur la vie privée.
        RegistryEditor registry = new(journal);
        registry.Set(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\System", "EnableFirstLogonAnimation", 0, RegistryValueKind.DWord);
        registry.Set(@"SOFTWARE\Policies\Microsoft\Windows\OOBE", "DisablePrivacyExperience", 1, RegistryValueKind.DWord);
        foreach (int size in AccountPictureSizes)
        {
            registry.Set($@"SOFTWARE\Microsoft\Windows\CurrentVersion\AccountPicture\Users\{sid}", $"Image{size}", _paths.AccountPicture, RegistryValueKind.String);
        }

        StartWatching(installation);
        _checkAsked.Release();
    }

    /// <summary>
    /// Sans surveillance, un contrôle s'ouvrirait sans écrans ni copie gardée. Après une erreur, ou un retrait commencé puis abandonné,
    /// elle repart toute seule.
    /// </summary>
    private void EnsureWatching(Action<Installation> start)
    {
        if (_installation is null || _controller is not null)
        {
            return;
        }

        lock (_maintenance)
        {
            if (_installation is not { } installation || _controller is not null || DateTimeOffset.Now - _undone < UndoPatience)
            {
                return;
            }

            try
            {
                start(installation);
            }
            catch (Exception e) when (e is not OutOfMemoryException)
            {
                _log.Write($"La surveillance n'a pas démarré : {e.Message}"); // Nouvel essai dans une minute.
            }
        }
    }

    private void Remember(Installation installation)
    {
        _installationStore.Write(installation);
        _installation = installation;
    }

    /// <summary>Remet une partie de Windows comme avant. Peut être redemandé sans danger.</summary>
    private Reply Undo(UndoStep step)
    {
        lock (_maintenance)
        {
            if (_controller is not null && !IsIdle)
            {
                return Reply.Failure("Un contrôle est en cours. Fermer d'abord sa session.");
            }

            _undone = DateTimeOffset.Now;
            _controller = null;
            _visibility = null;
            string? failure;
            try
            {
                failure = step switch
                {
                    UndoStep.Internet => RestoreInternet(),
                    UndoStep.Software => Revert(c => c.Kind != ChangeKind.Account),
                    _ => Revert(c => c.Kind == ChangeKind.Account) ?? ForgetAccount(),
                };
            }
            catch (Exception e) when (e is not OutOfMemoryException)
            {
                failure = e.Message;
            }

            _log.Write($"Retrait, {step} : {failure ?? "rétabli"}");
            return failure is null ? Reply.Success : Reply.Failure(failure);
        }
    }

    private string? RestoreInternet()
    {
        ReleaseMachine();
        return null;
    }

    private void ReleaseMachine()
    {
        if (_machine is { } machine)
        {
            machine.Dispose();
            _closing = machine.Closing;
            _machine = null;
        }
    }

    private string? Revert(Func<SystemChange, bool> filter)
    {
        _closing.Wait(); // Sinon, un dossier pourrait se refermer juste après avoir été rouvert.
        IReadOnlyList<RevertFailure> failures = new ChangeJournal(_paths.Journal).Revert(new SystemReverter(), filter);
        return failures.Count == 0
            ? null
            : string.Join(Environment.NewLine, failures.Select(f => $"{f.Change.Kind} {f.Change.Target} {f.Change.Name} : {f.Reason}"));
    }

    private string? ForgetAccount()
    {
        File.Delete(_paths.Installation);
        File.Delete(_paths.Installation + ".bak");
        _installation = null;
        return null;
    }
}
