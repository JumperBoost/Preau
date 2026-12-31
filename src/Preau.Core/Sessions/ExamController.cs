using Preau.Core.Copies;
using Preau.Core.Settings;
using Preau.Core.Storage;

namespace Preau.Core.Sessions;

/// <summary>La session Windows du compte de contrôle.</summary>
/// <param name="Id">Numéro donné par Windows.</param>
/// <param name="Key">Reste le même tant que la session est ouverte, et ne resert jamais.</param>
/// <param name="IsInFront">Faux si l'écran montre un autre compte, ou l'écran de connexion.</param>
/// <param name="IsAdministratorInFront">Vrai si l'écran montre un compte administrateur.</param>
public sealed record ExamSession(uint Id, string Key, bool IsInFront, bool IsAdministratorInFront = false);

/// <summary>Ce que le contrôleur demande à Windows.</summary>
public interface IExamMachine
{
    ExamSession? FindSession();

    /// <summary>Coupe Internet et refuse les mots de passe administrateur. Rappelé à chaque passage.</summary>
    /// <returns>Faux si une carte réseau est restée allumée.</returns>
    bool Isolate();

    /// <summary>Remet Internet et les mots de passe administrateur.</summary>
    void Release();

    /// <summary>Ouvre les écrans de Préau dans la session, s'ils n'y sont pas déjà.</summary>
    void ShowApp(ExamSession session);

    /// <summary>Règle le filtre des logiciels sur un mode, sans attendre.</summary>
    void ApplyMode(ExamMode mode);

    /// <summary>Ferme ce qui est ouvert sans y être autorisé, si le filtre de Windows l'a laissé passer.</summary>
    /// <returns>Les noms des programmes fermés que l'élève a pu ouvrir.</returns>
    IReadOnlyList<string> CloseForbidden(ExamSession session);

    /// <summary>Ferme au compte de contrôle ce que l'élève a pu préparer ailleurs sur le PC, sans attendre.</summary>
    void ClosePrepared();

    /// <summary>Remet les réglages du bureau, que l'élève ou Windows a pu changer.</summary>
    void ResetDesktopSettings();

    /// <summary>Le Bureau et les autres dossiers du compte où l'élève peut écrire.</summary>
    WorkFolder OpenWorkFolder();

    void LogOff(ExamSession session);
}

public enum ExamPhase
{
    /// <summary>Aucune session de contrôle.</summary>
    Idle,

    /// <summary>L'élève choisit un mode.</summary>
    Choosing,

    Working,

    /// <summary>La copie est gardée, la session se ferme.</summary>
    Closing,
}

public enum StartKind
{
    New,

    /// <summary>Reprendre la copie déjà rendue.</summary>
    Previous,

    /// <summary>Continuer après une panne.</summary>
    AfterFailure,
}

/// <summary>Un logiciel que Préau a dû fermer lui-même.</summary>
public sealed record ClosedProgram(string Name, DateTimeOffset Time);

/// <summary>Ce qu'un élève peut retrouver en ouvrant le compte.</summary>
/// <param name="Save">Dernier enregistrement de cette copie. Null si elle est vide.</param>
public sealed record StudentOpening(string StudentId, Opening Opening, string ModeId, DateTimeOffset? Save);

/// <summary>Ce que les écrans affichent. Une photo prise à un instant donné.</summary>
public sealed record ExamStatus
{
    public required ExamPhase Phase { get; init; }

    /// <summary>Pendant le choix : les élèves qui ont une copie à reprendre ou à continuer. Les autres commencent une feuille.</summary>
    public IReadOnlyList<StudentOpening> Openings { get; set; } = [];

    /// <summary>Qui passe le contrôle. Null avant le choix.</summary>
    public string? StudentId { get; init; }

    public string? ModeId { get; init; }

    public DateTimeOffset? Start { get; init; }

    /// <summary>L'instant où le chronomètre était à zéro.</summary>
    public DateTimeOffset? ClockStart { get; init; }

    /// <summary>Le dernier fichier écrit par l'élève, d'après sa date sur le disque.</summary>
    public DateTimeOffset? LastSave { get; init; }

    /// <summary>La copie ne s'enregistre plus dans les copies gardées.</summary>
    public bool SaveFailing { get; init; }

    public bool InternetCut { get; init; }

    public ClosedProgram? Closed { get; init; }
}

/// <summary>
/// Déroule une séance : ouverture, enregistrements, fermeture. Appelé toutes les deux secondes et à chaque demande de l'élève.
/// Aucune erreur de Windows n'arrête une séance : l'élève doit toujours pouvoir écrire.
/// </summary>
public sealed class ExamController(
    IExamMachine machine, CopyLibrary copies, SessionStore store, Func<PreauSettings> settings, TimeProvider clock, Action<string> log)
{
    private static readonly TimeSpan SaveInterval = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan StartupTime = TimeSpan.FromSeconds(30);

    // Un antivirus peut tenir un fichier un court instant.
    private const int CleaningAttempts = 3;
    private static readonly TimeSpan CleaningPause = TimeSpan.FromMilliseconds(400);

    private readonly Lock _lock = new();
    private readonly HashSet<string> _closedNames = [];
    private ExamSession? _session;
    private SessionState? _state;

    /// <summary>La séance d'avant, que l'élève retrouve si la nouvelle se ferme sans rien d'écrit.</summary>
    private SessionState? _replaced;

    /// <summary>La dernière séance de chaque élève, lue à l'ouverture du compte.</summary>
    private IReadOnlyList<SessionState> _previous = [];
    private IReadOnlyList<StudentOpening> _openings = [];
    private ExamPhase _phase;
    private DateTimeOffset? _lastSave;
    private DateTimeOffset _keptAt;
    private bool _saveFailing;
    private bool _internetCut;
    private ClosedProgram? _closed;

    /// <summary>Ouverture, choix du mode, ou retour dans la session après un autre compte, un verrouillage ou une veille.</summary>
    private DateTimeOffset _arrivedAt;

    private DateTimeOffset Now => clock.GetLocalNow();

    public ExamStatus Status
    {
        get
        {
            lock (_lock)
            {
                return new ExamStatus
                {
                    Phase = _phase,
                    Openings = _state is null ? _openings : [],
                    StudentId = _state?.StudentId,
                    ModeId = _state?.ModeId,
                    Start = _state?.Start,
                    ClockStart = _state?.ClockStart,
                    LastSave = _lastSave,
                    SaveFailing = _saveFailing,
                    InternetCut = _internetCut,
                    Closed = _closed,
                };
            }
        }
    }

    public void Tick()
    {
        lock (_lock)
        {
            ExamSession? session = machine.FindSession();
            if (_session is not null && session?.Key != _session.Key)
            {
                OnSessionGone();
            }

            if (session is null)
            {
                machine.Release();
                _internetCut = false;
                return;
            }

            if (_session is null)
            {
                OnSessionOpened(session);
            }

            if (session.IsInFront && _session is not { IsInFront: true })
            {
                _arrivedAt = Now;
                Try("Fichiers préparés", machine.ClosePrepared);
            }

            _session = session;
            if (!session.IsInFront && (_phase != ExamPhase.Working || session.IsAdministratorInFront))
            {
                // Quelqu'un d'autre utilise le PC : il garde Internet, la session de contrôle reste bloquée par son compte.
                machine.Release();
                _internetCut = false;
                return;
            }

            // Pendant un contrôle, passer sur son compte habituel ne rend pas Internet à l'élève.
            _internetCut = machine.Isolate();
            if (!session.IsInFront)
            {
                return;
            }

            if (_phase != ExamPhase.Closing)
            {
                Try("Ouverture des écrans", () => machine.ShowApp(session));
            }

            // Un programme qui se rouvre tout seul est refermé sans rien dire : un message sans fin empêcherait d'écrire.
            foreach (string name in machine.CloseForbidden(session).Where(_closedNames.Add))
            {
                log($"Logiciel fermé par Préau : {name}");

                // En arrivant, ce sont des programmes lancés par Windows : l'élève n'y est pour rien.
                if (_phase == ExamPhase.Working && Now - _arrivedAt > StartupTime)
                {
                    _closed = new ClosedProgram(name, Now);
                }
            }

            if (_phase == ExamPhase.Working && Now - _keptAt >= SaveInterval)
            {
                Save();
            }
        }
    }

    /// <summary>L'élève a dit qui il est, et choisi un mode.</summary>
    public void Start(string studentId, string modeId, StartKind kind)
    {
        lock (_lock)
        {
            if (_phase != ExamPhase.Choosing || _session is null)
            {
                throw new InvalidOperationException("Aucun contrôle à commencer.");
            }

            ExamMode mode = settings().FindMode(modeId) ?? throw new InvalidOperationException("Ce mode n'existe plus.");
            Student student = settings().ActiveStudents.FirstOrDefault(s => s.Id == studentId)
                ?? throw new InvalidOperationException("Cet élève n'est plus dans Préau.");
            CopyVault vault = copies.Of(student.Id);
            Opening opening = _openings.FirstOrDefault(o => o.StudentId == student.Id)?.Opening ?? Opening.New;
            SessionState? resumed = (kind, opening) is (StartKind.Previous, Opening.OfferPrevious) or (StartKind.AfterFailure, Opening.ContinueAfterFailure)
                ? _previous.First(p => p.StudentId == student.Id)
                : null;
            if (Last is { } last && last.StudentId != resumed?.StudentId)
            {
                PutAway(last, isOther: last.StudentId != student.Id);
            }

            if (resumed is not null)
            {
                Try("Reprise de la copie", () =>
                {
                    WorkFolder work = machine.OpenWorkFolder();
                    _ = kind == StartKind.Previous
                        ? vault.Restore(resumed.CopyFolder, work)
                        : vault.RestoreMissing(resumed.CopyFolder, work);
                });
                _state = resumed with { IsOpen = true, LastActivity = Now, ModeId = mode.Id, WindowsSession = _session.Key };
                _replaced = null;
            }
            else
            {
                _replaced = _previous.FirstOrDefault(p => p.StudentId == student.Id);
                CopyRecord record = new() { Start = Now, ModeName = mode.Name };
                _state = new SessionState
                {
                    StudentId = student.Id,
                    Start = Now,
                    ClockStart = Now,
                    LastActivity = Now,
                    CopyFolder = vault.Create(record),
                    ModeId = mode.Id,
                    IsOpen = true,
                    WindowsSession = _session.Key,
                };
            }

            store.Write(_state);
            _phase = ExamPhase.Working;
            _arrivedAt = Now;
            _closed = null;
            _lastSave = _state.LastSave;
            _keptAt = default;
            _saveFailing = false;
            Try("Réglage du filtre", () => machine.ApplyMode(mode));
        }
    }

    /// <summary>Le PC s'est éteint pendant un autre contrôle, ou un fichier a résisté : le tout est gardé, puis quitte le Bureau.</summary>
    /// <param name="isOther">Le travail d'un autre élève. Il ne doit être ni lu, ni rangé avec la nouvelle copie : on ne commence pas sans l'avoir retiré.</param>
    private void PutAway(SessionState last, bool isOther)
    {
        for (int attempt = 0; attempt < CleaningAttempts; attempt++)
        {
            Try("Remise à neuf du compte", () =>
            {
                WorkFolder work = machine.OpenWorkFolder();
                if (IsLeftOnDesktop(last))
                {
                    CopyVault left = copies.Of(last.StudentId);
                    left.RestoreMissing(last.CopyFolder, work); // Un fichier abîmé ne doit pas remplacer le bon.
                    left.Save(last.CopyFolder, work);
                    store.Write(last); // Avec l'heure de ce qui était sur le Bureau, pour le dire quand cet élève reviendra.
                    ClearWork();
                }
                else if (work.ListWork().Count > 0)
                {
                    ClearWork();
                }
            });

            bool isLeft = false;
            Try("Lecture du Bureau", () => isLeft = machine.OpenWorkFolder().ListWork().Count > 0);
            if (!isLeft)
            {
                return;
            }

            Thread.Sleep(CleaningPause);
        }

        if (isOther)
        {
            throw new InvalidOperationException("Le travail d'un autre élève est encore ouvert. Réessayer, ou redémarrer le PC.");
        }
    }

    /// <summary>Enregistre maintenant, et compare avec ce qui est à l'écran.</summary>
    /// <returns>Vrai si la copie gardée est identique.</returns>
    public bool SaveNow()
    {
        lock (_lock)
        {
            return _phase is ExamPhase.Working or ExamPhase.Closing && KeepAll();
        }
    }

    public void MarkDelivered()
    {
        lock (_lock)
        {
            if (_state is not null && Vault.ReadRecord(_state.CopyFolder) is { } record)
            {
                Vault.WriteRecord(_state.CopyFolder, record with { DeliveredToKey = true });
            }
        }
    }

    /// <summary>Remet le chronomètre à zéro, ou l'annule en redonnant l'instant d'avant.</summary>
    public void SetClock(DateTimeOffset start)
    {
        lock (_lock)
        {
            if (_state is not null)
            {
                _state = _state with { ClockStart = start < _state.Start ? _state.Start : start > Now ? Now : start };
                store.Write(_state);
            }
        }
    }

    /// <summary>L'élève a fini : dernier enregistrement, puis fermeture de la session Windows.</summary>
    /// <returns>Faux si la copie n'a pas pu être gardée. La session reste alors ouverte.</returns>
    public bool Close()
    {
        lock (_lock)
        {
            if (_session is null)
            {
                return true;
            }

            if (_phase == ExamPhase.Working && !KeepAll())
            {
                return false;
            }

            MarkClosed();
            _phase = ExamPhase.Closing;
            machine.LogOff(_session);
            return true;
        }
    }

    private void OnSessionOpened(ExamSession session)
    {
        Try("Réglages du bureau", machine.ResetDesktopSettings);
        _previous = store.ReadAll();
        if (_previous.FirstOrDefault(p => p.IsOpen && p.WindowsSession == session.Key) is { } current)
        {
            // Seul le service a été relancé : l'élève n'a rien vu.
            _state = current;
            _phase = ExamPhase.Working;
            log("Séance retrouvée après un arrêt du service.");
            return;
        }

        _state = null;
        _phase = ExamPhase.Choosing;
        if (Last is { } last && IsLeftOnDesktop(last))
        {
            Try("Heure de la feuille retrouvée", () => NoteLastWrite(last));
        }
        else
        {
            Try("Remise à neuf du compte", ClearWork);
        }

        _openings =
        [
            .. from student in settings().ActiveStudents
               let previous = _previous.FirstOrDefault(p => p.StudentId == student.Id)
               let opening = DecideOpening(previous)
               where opening != Opening.New
               select new StudentOpening(student.Id, opening, previous.ModeId, previous.LastSave),
        ];
    }

    /// <summary>La dernière séance, tous élèves confondus : c'est elle qui a pu laisser des fichiers.</summary>
    private SessionState? Last => _previous.MaxBy(p => p.LastActivity);

    private CopyVault Vault => copies.Of(_state!.StudentId);

    private Opening DecideOpening(SessionState? previous) =>
        previous is { IsOpen: false } && copies.Of(previous.StudentId).ReadRecord(previous.CopyFolder) is null
            ? Opening.New // Rien n'avait été écrit, ou la copie a été supprimée.
            : OpeningPolicy.Decide(previous, Now, TimeSpan.FromMinutes(settings().ResumeMinutes));

    /// <summary>Le PC s'est éteint : tout est encore sur le Bureau, peut-être plus récent que la copie gardée.</summary>
    private bool IsLeftOnDesktop(SessionState last) => DecideOpening(last) == Opening.ContinueAfterFailure;

    /// <summary>LibreOffice a pu enregistrer après le dernier passage du service.</summary>
    private void NoteLastWrite(SessionState last)
    {
        WorkFolder work = machine.OpenWorkFolder();
        DateTimeOffset? written = work.ListEditedSince(last.Start)
            .Where(f => !work.IsDamaged(f))
            .Max(f => (DateTimeOffset?)f.Modified);
        if (written > last.LastSave || last.LastSave is null)
        {
            _previous = [.. _previous.Select(p => p == last ? p with { LastSave = written } : p)];
        }
    }

    /// <summary>L'élève a fermé, ou bien le PC s'éteint.</summary>
    private void OnSessionGone()
    {
        if (_phase == ExamPhase.Working)
        {
            Save();
            MarkClosed();
        }

        if (_phase != ExamPhase.Choosing || Last is not { } last || !IsLeftOnDesktop(last))
        {
            Try("Remise à neuf du compte", ClearWork);
            Try("Séance sans réponse", DiscardUnanswered);
        }

        _session = null;
        _state = null;
        _replaced = null;
        _phase = ExamPhase.Idle;
        _openings = [];
        _previous = [];
        _lastSave = null;
        _keptAt = default;
        _saveFailing = false;
        _closed = null;
        _closedNames.Clear();
    }

    /// <summary>N'efface que ce qui est déjà gardé à l'identique.</summary>
    private void ClearWork()
    {
        WorkFolder work = machine.OpenWorkFolder();
        SessionState? owner = _state ?? Last;
        CopyVault vault = copies.Of(owner?.StudentId ?? settings().ActiveStudents[0].Id);
        string? folder = owner?.CopyFolder;
        if (work.ListWork().Count > 0 && (folder is null || !vault.Contains(folder, work)))
        {
            folder = vault.Create(new CopyRecord { Start = Now, End = Now, ModeName = "Fichiers retrouvés" });
            vault.Save(folder, work);
        }

        work.Clear(vault, folder ?? "");
    }

    /// <summary>Enregistre, puis compare. Un fichier changé sans que sa taille ni sa date le disent est alors recopié de force.</summary>
    private bool KeepAll() => Save() && (Matches() || (Save(isForced: true) && Matches()));

    private bool Save(bool isForced = false)
    {
        try
        {
            WorkFolder work = machine.OpenWorkFolder();
            DateTimeOffset? written = work.ListEditedSince(_state!.Start).Max(f => (DateTimeOffset?)f.Modified);
            if (Vault.Save(_state.CopyFolder, work, isForced) > 0 && Vault.ReadRecord(_state.CopyFolder) is { DeliveredToKey: true } record)
            {
                // La clé porte maintenant une version plus ancienne.
                Vault.WriteRecord(_state.CopyFolder, record with { DeliveredToKey = false });
            }

            _keptAt = Now;
            _lastSave = written;
            _state = _state with { LastActivity = Now, LastSave = written };
            store.Write(_state);
            _saveFailing = false;
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            log($"Enregistrement impossible : {e.Message}");
            _saveFailing = true;
            return false;
        }
    }

    private bool Matches()
    {
        try
        {
            return Vault.Contains(_state!.CopyFolder, machine.OpenWorkFolder());
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            log($"Vérification impossible : {e.Message}");
            return false;
        }
    }

    private void MarkClosed()
    {
        if (_state is null)
        {
            return;
        }

        _state = _state with { IsOpen = false, LastActivity = Now };
        Try("Fermeture de la séance", () =>
        {
            store.Write(_state);
            if (Vault.DeleteIfEmpty(_state.CopyFolder))
            {
                OfferReplaced();
            }
            else if (Vault.ReadRecord(_state.CopyFolder) is { } record)
            {
                Vault.WriteRecord(_state.CopyFolder, record with { End = Now });
            }
        });
    }

    /// <summary>
    /// L'élève n'a rien écrit, seul le sujet était sur le Bureau : l'écran de fin a dit « Pas de copie ».
    /// Rien n'est effacé pour autant, Gestion peut encore le sortir de la corbeille.
    /// </summary>
    private void DiscardUnanswered()
    {
        if (_state is { IsOpen: false } && Vault.ReadRecord(_state.CopyFolder) is { } record
            && !Vault.HasWorkSince(_state.CopyFolder, _state.Start) && machine.OpenWorkFolder().ListWork().Count == 0)
        {
            Vault.WriteRecord(_state.CopyFolder, record with { IsUnanswered = true });
            copies.Delete(_state.StudentId, _state.CopyFolder);
            OfferReplaced();
        }
    }

    /// <summary>La copie d'avant redevient celle qu'on peut reprendre.</summary>
    private void OfferReplaced()
    {
        if (_replaced is not null)
        {
            store.Write(_replaced with { IsOpen = false });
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
            log($"{what} : {e.Message}");
        }
    }
}
