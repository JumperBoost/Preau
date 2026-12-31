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
    /// <returns>Les noms des programmes fermés.</returns>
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

/// <summary>Ce que les écrans affichent. Une photo prise à un instant donné.</summary>
public sealed record ExamStatus
{
    public required ExamPhase Phase { get; init; }

    public Opening Opening { get; init; }

    /// <summary>Dernier enregistrement de la copie qu'on peut reprendre ou continuer. Null si elle est vide.</summary>
    public DateTimeOffset? PreviousSave { get; init; }

    public string? ModeId { get; init; }

    public DateTimeOffset? Start { get; init; }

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
    IExamMachine machine, CopyVault vault, JsonStore<SessionState> store, Func<PreauSettings> settings, TimeProvider clock, Action<string> log)
{
    private static readonly TimeSpan SaveInterval = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan StartupTime = TimeSpan.FromSeconds(30);

    private readonly Lock _lock = new();
    private readonly HashSet<string> _closedNames = [];
    private ExamSession? _session;
    private SessionState? _state;
    private SessionState? _previous;
    private Opening _opening;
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
                    Opening = _opening,
                    PreviousSave = _opening == Opening.New ? null : _previous?.LastSave,
                    ModeId = _state?.ModeId ?? (_opening == Opening.New ? null : _previous?.ModeId),
                    Start = _state?.Start,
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

    /// <summary>L'élève a choisi un mode.</summary>
    public void Start(string modeId, StartKind kind)
    {
        lock (_lock)
        {
            if (_phase != ExamPhase.Choosing || _session is null)
            {
                throw new InvalidOperationException("Aucun contrôle à commencer.");
            }

            ExamMode mode = settings().FindMode(modeId) ?? throw new InvalidOperationException("Ce mode n'existe plus.");
            bool resume = _previous is not null
                && (kind == StartKind.Previous && _opening == Opening.OfferPrevious
                    || kind == StartKind.AfterFailure && _opening == Opening.ContinueAfterFailure);
            if (resume)
            {
                Try("Reprise de la copie", () =>
                {
                    WorkFolder work = machine.OpenWorkFolder();
                    _ = kind == StartKind.Previous
                        ? vault.Restore(_previous!.CopyFolder, work)
                        : vault.RestoreMissing(_previous!.CopyFolder, work);
                });
                _state = _previous! with { IsOpen = true, LastActivity = Now, ModeId = mode.Id, WindowsSession = _session.Key };
            }
            else
            {
                CopyRecord record = new() { Start = Now, ModeName = mode.Name };
                _state = new SessionState
                {
                    Start = Now,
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
            if (_state is not null && vault.ReadRecord(_state.CopyFolder) is { } record)
            {
                vault.WriteRecord(_state.CopyFolder, record with { DeliveredToKey = true });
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
        _previous = store.Read();
        if (_previous is { IsOpen: true } && _previous.WindowsSession == session.Key)
        {
            // Seul le service a été relancé : l'élève n'a rien vu.
            _state = _previous;
            _phase = ExamPhase.Working;
            log("Séance retrouvée après un arrêt du service.");
            return;
        }

        if (_previous is { IsOpen: false } && vault.ReadRecord(_previous.CopyFolder) is null)
        {
            _previous = null; // Rien n'avait été écrit, ou la copie a été effacée.
        }

        _state = null;
        _opening = OpeningPolicy.Decide(_previous, Now, TimeSpan.FromMinutes(settings().ResumeMinutes));
        _phase = ExamPhase.Choosing;
        if (_opening != Opening.ContinueAfterFailure)
        {
            Try("Remise à neuf du compte", ClearWork);
            return;
        }

        Try("Heure de la feuille retrouvée", () =>
        {
            // LibreOffice a pu enregistrer après le dernier passage du service.
            WorkFolder work = machine.OpenWorkFolder();
            DateTimeOffset? written = work.ListEditedSince(_previous!.Start)
                .Where(f => !work.IsDamaged(f))
                .Max(f => (DateTimeOffset?)f.Modified);
            if (written > _previous.LastSave || _previous.LastSave is null)
            {
                _previous = _previous with { LastSave = written };
            }
        });
    }

    /// <summary>L'élève a fermé, ou bien le PC s'éteint.</summary>
    private void OnSessionGone()
    {
        if (_phase == ExamPhase.Working)
        {
            Save();
            MarkClosed();
        }

        if (_phase != ExamPhase.Choosing || _opening != Opening.ContinueAfterFailure)
        {
            Try("Remise à neuf du compte", ClearWork);
        }

        _session = null;
        _state = null;
        _phase = ExamPhase.Idle;
        _opening = Opening.New;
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
        string? folder = (_state ?? _previous)?.CopyFolder;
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
            if (vault.Save(_state.CopyFolder, work, isForced) > 0 && vault.ReadRecord(_state.CopyFolder) is { DeliveredToKey: true } record)
            {
                // La clé porte maintenant une version plus ancienne.
                vault.WriteRecord(_state.CopyFolder, record with { DeliveredToKey = false });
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
            return vault.Contains(_state!.CopyFolder, machine.OpenWorkFolder());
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
            if (!vault.DeleteIfEmpty(_state.CopyFolder) && vault.ReadRecord(_state.CopyFolder) is { } record)
            {
                vault.WriteRecord(_state.CopyFolder, record with { End = Now });
            }
        });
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
