using System.Collections.ObjectModel;
using System.Globalization;
using Avalonia.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Preau.Core.Checks;
using Preau.Core.Copies;
using Preau.Core.Link;
using Preau.Core.Sessions;
using Preau.Core.Settings;

namespace Preau.App.Exam;

internal enum ExamPage
{
    Preparing,

    /// <summary>« Qui passe le contrôle ? », seulement s'il y a plusieurs élèves sur ce PC.</summary>
    Who,
    Choice,

    /// <summary>L'élève écrit : seule l'étiquette est visible.</summary>
    Working,
    Finish,
}

/// <summary>Un mode sur l'écran de choix.</summary>
internal sealed partial class ModeChoice(ExamMode mode, int index) : ObservableObject
{
    private const int PictureCount = 3;

    public ExamMode Mode { get; } = mode;

    public string Name => Mode.Name;

    public string Description => Mode.Describe();

    public IBrush Color { get; } = new SolidColorBrush(Avalonia.Media.Color.Parse(mode.Color)).ToImmutable();

    /// <summary>Les objets posés sur la table changent avec le mode.</summary>
    public string Picture { get; } = $"bureau-{(index % PictureCount) + 1}";

    [ObservableProperty]
    public partial bool IsSelected { get; set; }
}

/// <summary>Un élève sur l'écran « Qui passe le contrôle ? ».</summary>
/// <param name="hint">Ce qui l'attend, s'il a une copie à continuer ou à reprendre.</param>
internal sealed partial class StudentChoice(Student student, string? hint) : ObservableObject
{
    public Student Student { get; } = student;

    public string Name => Student.Label;

    public string? Hint { get; } = hint;

    [ObservableProperty]
    public partial bool IsSelected { get; set; }
}

/// <summary>Une étape de la préparation.</summary>
internal sealed partial class PreparationStep(string text) : ObservableObject
{
    public string Text { get; } = text;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Picture), nameof(Weight))]
    public partial bool IsDone { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Picture), nameof(Weight))]
    public partial bool IsCurrent { get; set; }

    public string? Picture => IsDone ? "coche" : IsCurrent ? "points" : null;

    public FontWeight Weight => IsCurrent && !IsDone ? FontWeight.Bold : FontWeight.Normal;
}

/// <summary>Le déroulé d'un contrôle, vu par l'élève.</summary>
internal sealed partial class ExamFlow : ObservableObject
{
    private const int RoomyModes = 3;
    private const int VisibleStudents = 4;

    private static readonly TimeSpan SaveInterval = TimeSpan.FromMinutes(1);
    private static readonly TimeSpan SaveAlert = TimeSpan.FromMinutes(3);
    private static readonly CultureInfo French = CultureInfo.GetCultureInfo("fr-FR");

    private readonly IExamDesk _desk;
    private readonly PreauSettings _settings;
    private readonly TimeProvider _clock;
    private readonly Action<Appearance> _applyAppearance;
    private IReadOnlyList<StudentOpening> _openings = [];
    private Student _student;
    private SavedWork _saved = new([], []);
    private DateTimeOffset _start;
    private DateTimeOffset? _closedSeen;
    private bool _unanswered;
    private bool _hasOffice = true;
    private DateTimeOffset _shownAt;
    private DateTimeOffset _askedAt;

    /// <summary>LibreOffice a confirmé qu'à ce moment, tout ce qui était à l'écran était sur le disque.</summary>
    private DateTimeOffset? _savedAt;

    public ExamFlow(IExamDesk desk, PreauSettings settings, TimeProvider clock, Action<Appearance> applyAppearance)
    {
        _desk = desk;
        _settings = settings;
        _clock = clock;
        _applyAppearance = applyAppearance;
        _student = settings.ActiveStudents[0];
        _start = clock.GetLocalNow();
        Modes = [.. settings.Modes.Select((m, i) => new ModeChoice(m, i))];
        Select(Modes[0]);
        Today = Describe(clock.GetLocalNow());
        SetStep(0);
    }

    public ObservableCollection<ModeChoice> Modes { get; }

    /// <summary>Quatre modes tiennent sur la feuille. Au-delà, une ligne coupée montre que la liste continue.</summary>
    public double ModeHeight => Modes.Count > RoomyModes ? 84 : 112;

    public double ModesHeight => ModeHeight * (Modes.Count > RoomyModes + 1 ? RoomyModes + 1.5 : Modes.Count);

    /// <summary>Vide s'il n'y a qu'un élève.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasStudents), nameof(StudentsHeight))]
    public partial IReadOnlyList<StudentChoice> Students { get; private set; } = [];

    public bool HasStudents => Students.Count > 0;

    /// <summary>Au-delà de quatre, une ligne coupée montre que la liste continue.</summary>
    public double StudentsHeight => 84 * Math.Min(Students.Count, VisibleStudents + 0.5);

    public ObservableCollection<PreparationStep> Steps { get; } =
        [new("Internet est coupé"), new("Les aides sont prêtes"), new("La feuille s'ouvre")];

    public LabelState Label { get; } = new();

    public FinishState Finish { get; } = new();

    [ObservableProperty]
    public partial ExamPage Page { get; private set; } = ExamPage.Preparing;

    [ObservableProperty]
    public partial ModeChoice Selected { get; private set; } = null!;

    [ObservableProperty]
    public partial Message? Message { get; private set; }

    /// <summary>« Pas de lecture à voix haute » : une aide du mode choisi manque, le contrôle peut commencer quand même.</summary>
    [ObservableProperty]
    public partial string? WarningTitle { get; private set; }

    [ObservableProperty]
    public partial string? WarningText { get; private set; }

    [ObservableProperty]
    public partial string Today { get; private set; }

    private HealthReport? Report { get; set; }

    public static string Time(DateTimeOffset time) => time.LocalDateTime.ToString("H' h 'mm", French);

    /// <summary>Attend le service, puis montre le bon écran.</summary>
    public async Task StartAsync()
    {
        _ = _desk.PrepareSessionAsync();
        await _desk.KeepFileTypesAsync();
        Reply reply = await _desk.SendAsync(new Request { Kind = RequestKind.Status });
        while (reply.Exam is null or { Phase: ExamPhase.Idle })
        {
            await Task.Delay(500);
            reply = await _desk.SendAsync(new Request { Kind = RequestKind.Status });
        }

        Report = reply.Report;
        _hasOffice = _desk.HasOffice && !reply.Installing.Any(i => i.Id == InstallState.Office && i.IsRunning);
        ExamStatus status = reply.Exam;
        _openings = status.Openings;
        Today = Describe(_clock.GetLocalNow());
        UpdateWarning();
        if (status.Phase == ExamPhase.Working && _settings.FindMode(status.ModeId) is { } current)
        {
            // Préau a été relancé pendant le contrôle : la copie est toujours à l'écran.
            Use(_settings.FindStudent(status.StudentId) ?? _student);
            Select(Modes.First(m => m.Mode.Id == current.Id));
            _start = status.Start ?? _start;
            ShowLabel(status);
            return;
        }

        AskWho(reply.ExpectedStudentId);
        Message = _hasOffice
            ? OfferPrevious()
            : Message.Create(
                "attention",
                "LibreOffice n'est pas installé",
                "Aucune feuille ne pourra s'ouvrir pour écrire. Appeler le professeur.",
                ("Fermer la session", CloseNowAsync),
                ("Continuer sans", () =>
                {
                    Message = OfferPrevious();
                    return Task.CompletedTask;
                }
        ));
    }

    /// <summary>Avec un seul élève, il n'y a rien à demander.</summary>
    private void AskWho(string? expected)
    {
        IReadOnlyList<Student> all = _settings.ActiveStudents;
        if (all.Count == 1)
        {
            Use(all[0]);
            Page = ExamPage.Choice;
            return;
        }

        // Après une panne, c'est presque toujours le même élève qui revient.
        string? likely = _openings.FirstOrDefault(o => o.Opening == Opening.ContinueAfterFailure)?.StudentId ?? expected;
        Students = [.. all.Select(s => new StudentChoice(s, DescribeOpening(s.Id)) { IsSelected = s.Id == likely })];
        ContinueAsStudentCommand.NotifyCanExecuteChanged();
        Page = ExamPage.Who;
    }

    private string? DescribeOpening(string studentId) => _openings.FirstOrDefault(o => o.StudentId == studentId) switch
    {
        { Opening: Opening.ContinueAfterFailure } => "Une copie à continuer, le PC s'est éteint",
        { Opening: Opening.OfferPrevious, Save: { } save } => $"Une copie enregistrée à {Time(save)}",
        _ => null,
    };

    [RelayCommand]
    private void SelectStudent(StudentChoice choice)
    {
        foreach (StudentChoice student in Students)
        {
            student.IsSelected = student == choice;
        }

        ContinueAsStudentCommand.NotifyCanExecuteChanged();
    }

    [RelayCommand(CanExecute = nameof(HasSelectedStudent))]
    private void ContinueAsStudent()
    {
        Use(Students.First(s => s.IsSelected).Student);
        Page = ExamPage.Choice;
        Message = OfferPrevious();
    }

    private bool HasSelectedStudent() => Students.Any(s => s.IsSelected);

    /// <summary>« Ce n'est pas moi », sur l'écran suivant.</summary>
    [RelayCommand]
    private void ChangeStudent() => Page = ExamPage.Who;

    /// <summary>Les écrans prennent la police et le thème de l'élève, et l'étiquette son chronomètre.</summary>
    private void Use(Student student)
    {
        _student = student;
        Preferences preferences = _desk.LoadPreferences(student.Id);
        Label.Clock.Display = preferences.Clock;
        _applyAppearance(preferences.Appearance ?? _settings.Appearance);
        Today = HasStudents ? $"{student.Label}, {Describe(_clock.GetLocalNow(), isSentence: false)}" : Describe(_clock.GetLocalNow());
    }

    private Message? OfferPrevious()
    {
        if (Page != ExamPage.Choice || _openings.FirstOrDefault(o => o.StudentId == _student.Id) is not { } found)
        {
            return null;
        }

        ModeChoice? previous = Modes.FirstOrDefault(m => m.Mode.Id == found.ModeId);
        string time = found.Save is { } save ? Time(save) : "";
        return (found.Opening, previous) switch
        {
            (Opening.OfferPrevious, not null) => Message.Create(
                "question",
                "Reprendre la dernière copie ?",
                (time.Length > 0 ? $"Enregistrée à {time}. " : "") + "Une nouvelle feuille ne l'effacera pas.",
                ("Reprendre", () => BeginAsync(previous, StartKind.Previous)),
                ("Nouvelle feuille", CloseMessageAsync)),
            (Opening.ContinueAfterFailure, not null) => Message.Create(
                "coche",
                "Le contrôle peut continuer",
                time.Length > 0 ? $"Le PC s'est éteint. La copie est revenue comme elle était à {time}." : "Le PC s'est éteint. La feuille était encore vide.",
                ("Continuer", () => BeginAsync(previous, StartKind.AfterFailure))),
            _ => null,
        };
    }

    [RelayCommand]
    private void Select(ModeChoice choice)
    {
        foreach (ModeChoice mode in Modes)
        {
            mode.IsSelected = mode == choice;
        }

        Selected = choice;
        UpdateWarning();
    }

    [RelayCommand]
    private Task BeginAsync() => BeginAsync(Selected, StartKind.New);

    private async Task BeginAsync(ModeChoice choice, StartKind kind)
    {
        Message = null;
        Select(choice);
        Page = ExamPage.Preparing;
        SetStep(0);
        Reply reply = await _desk.SendAsync(new Request { Kind = RequestKind.Start, StudentId = _student.Id, ModeId = choice.Mode.Id, Start = kind });
        if (!reply.Ok)
        {
            Page = ExamPage.Choice;
            Message = Message.Create("attention", "Appeler le professeur", reply.Message ?? "Le contrôle n'a pas pu commencer.", ("Réessayer", () => BeginAsync(choice, kind)));
            return;
        }

        _start = reply.Exam?.Start ?? _clock.GetLocalNow();
        SetStep(1);
        if (_hasOffice)
        {
            await _desk.PrepareOfficeAsync(choice.Mode);
            SetStep(2);
            await _desk.OpenSheetAsync();
        }

        ShowLabel(reply.Exam);
    }

    /// <summary>Appelé toutes les deux secondes.</summary>
    public async Task RefreshAsync()
    {
        if (Page == ExamPage.Finish)
        {
            Finish.SetKeys(await _desk.ListKeysAsync());
            return;
        }

        Today = Describe(_clock.GetLocalNow());
        await _desk.KeepFileTypesAsync();

        // Demandé aussi pendant le choix du mode : le service y apprend quelles fenêtres sont ouvertes.
        Reply reply = await _desk.SendAsync(new Request { Kind = RequestKind.Status });
        if (reply.Exam is not { } status || Page != ExamPage.Working)
        {
            return;
        }

        UpdateLabel(status);
        if (status.Closed is { } closed && closed.Time != _closedSeen)
        {
            _closedSeen = closed.Time;
            Message = Message.Create(
                "croix",
                "Ce logiciel reste fermé",
                $"« {closed.Name} » n'est pas autorisé pendant ce contrôle.",
                ("Revenir à la copie", CloseMessageAsync));
        }

        await SaveChangedAsync();
    }

    /// <summary>Appelé deux fois par seconde, pour que l'élève n'ait pas le temps d'ouvrir un fichier d'un dossier interdit.</summary>
    public async Task WatchExplorerAsync()
    {
        if (Page == ExamPage.Working && await _desk.CloseForbiddenFoldersAsync() && Page == ExamPage.Working)
        {
            Message = Message.Create(
                "croix",
                "Ce dossier reste fermé",
                "Pendant un contrôle, les fichiers sont sur le Bureau, dans Documents ou sur une clé.",
                ("Revenir à la copie", CloseMessageAsync));
        }
    }

    /// <summary>LibreOffice n'enregistre seul qu'après dix secondes sans clavier ni souris : Préau le lui demande chaque minute.</summary>
    private async Task SaveChangedAsync()
    {
        DateTimeOffset now = _clock.GetLocalNow();
        if (now - _askedAt < SaveInterval)
        {
            return;
        }

        _askedAt = now;
        _ = _desk.PrepareSessionAsync(); // À la première ouverture du compte, Windows ajoute encore ses applications pendant une minute ou deux.
        if (await _desk.SaveChangedAsync())
        {
            _savedAt = now;
        }
    }

    /// <summary>« Terminer » sur l'étiquette.</summary>
    [RelayCommand]
    private async Task FinishAsync()
    {
        Label.Save();
        DateTimeOffset now = _clock.GetLocalNow();
        _saved = await _desk.SaveAllAsync(_start);
        if (_saved.IsComplete)
        {
            _savedAt = now;
        }
        else
        {
            // Une fenêtre ouverte dans LibreOffice peut l'empêcher de répondre. Un deuxième échec ne retient pas l'élève.
            (string, Func<Task>) next = _unanswered ? ("Finir quand même", SaveCopyAsync) : ("Réessayer", FinishAsync);
            _unanswered = true;
            Message = Message.Create(
                "attention",
                "LibreOffice n'a pas tout enregistré",
                "Une fenêtre y est peut-être restée ouverte. Revenir, la fermer, puis terminer.",
                next,
                ("Revenir", BackToWorkAsync));
            return;
        }

        if (await _desk.FindUnsavedAsync() is { } title)
        {
            Message = Message.Create(
                "attention",
                "Un texte n'est pas enregistré",
                $"Il est dans « {title} ». Revenir, l'enregistrer avec Ctrl + S, puis terminer.",
                ("Revenir", BackToWorkAsync),
                ("Finir quand même", SaveCopyAsync));
            return;
        }

        await SaveCopyAsync();
    }

    private async Task SaveCopyAsync()
    {
        _unanswered = false;
        Reply reply = await _desk.SendAsync(new Request { Kind = RequestKind.Save });
        if (!reply.Ok)
        {
            Message = Message.Create(
                "attention",
                "Appeler le professeur",
                "La copie ne s'enregistre plus. Ne pas éteindre le PC : le texte est encore à l'écran.",
                ("Réessayer", FinishAsync),
                ("Revenir", BackToWorkAsync));
            return;
        }

        if (_saved.Files.Count == 0)
        {
            Message = Message.Create(
                "attention",
                _hasOffice ? "La feuille est vide" : "Aucun fichier à garder",
                _hasOffice ? "Le texte est peut-être dans un autre fichier, sur le Bureau." : "Rien n'a été enregistré sur ce PC pendant ce contrôle.",
                ("Revenir", BackToWorkAsync),
                ("Finir quand même", ShowFinishAsync));
            return;
        }

        await ShowFinishAsync();
    }

    [RelayCommand]
    private Task BackToWorkAsync()
    {
        Message = null;
        Page = ExamPage.Working;
        UpdateLabel(null);
        return Task.CompletedTask;
    }

    [RelayCommand]
    private async Task DeliverAsync(UsbKey key)
    {
        Message = null;
        Finish.Copying();
        DeliveryResult result = await _desk.DeliverAsync(key, _student.Name, _start, _saved);
        if (result.Succeeded)
        {
            await _desk.SendAsync(new Request { Kind = RequestKind.Delivered });
            Finish.Delivered();
            return;
        }

        Finish.Reset(await _desk.ListKeysAsync());
        (string title, string text) = result.Problem switch
        {
            DeliveryProblem.KeyFull => ("La clé est pleine", "La copie reste sur ce PC. Il faut une autre clé."),
            DeliveryProblem.KeyRemoved => ("La clé a été retirée trop tôt", "La copie reste sur ce PC. Rebrancher la clé pour recommencer."),
            DeliveryProblem.KeyProtected => ("La clé refuse la copie", "Elle est protégée en écriture. La copie reste sur ce PC. Il faut une autre clé."),
            DeliveryProblem.NothingToDeliver => ("Rien à copier", "Aucun fichier n'a été écrit pendant ce contrôle."),
            _ => ("La copie n'est pas arrivée sur la clé", "Elle reste sur ce PC. Recommencer, ou prendre une autre clé."),
        };
        Message = Message.Create("croix", title, text, ("Réessayer", () => DeliverAsync(key)), ("Fermer", CloseMessageAsync));
    }

    [RelayCommand]
    private Task CloseSessionAsync()
    {
        if (Finish.CanDeliver)
        {
            Message = Message.Create(
                "attention",
                "Fermer sans copier sur la clé ?",
                "La copie reste sur ce PC, mais le professeur ne l'a pas encore.",
                Finish.OnlyKey is { } key ? ("Copier sur la clé", () => DeliverAsync(key)) : ("Choisir une clé", CloseMessageAsync),
                ("Fermer", CloseNowAsync));
            return Task.CompletedTask;
        }

        return CloseNowAsync();
    }

    private async Task CloseNowAsync()
    {
        Message = null;
        Finish.Closing();
        Reply reply = await _desk.SendAsync(new Request { Kind = RequestKind.Close });
        if (!reply.Ok)
        {
            Finish.Reset(await _desk.ListKeysAsync());
            Message = Message.Create(
                "attention",
                "Appeler le professeur",
                "La copie n'a pas pu être gardée. Ne pas éteindre le PC.",
                ("Réessayer", CloseNowAsync),
                ("Revenir", BackToWorkAsync));
        }
    }

    private async Task ShowFinishAsync()
    {
        Message = null;
        Finish.Describe(_saved, Time(_clock.GetLocalNow()));
        Finish.Reset(await _desk.ListKeysAsync());
        Page = ExamPage.Finish;
    }

    private Task CloseMessageAsync()
    {
        Message = null;
        return Task.CompletedTask;
    }

    private void ShowLabel(ExamStatus? status)
    {
        Label.Mode = Selected.Name;
        Label.ModeColor = Selected.Color;
        _shownAt = _askedAt = _clock.GetLocalNow();
        Label.Clock.Begin(status?.ClockStart ?? _start, _shownAt);
        _savedAt = null;
        Page = ExamPage.Working;
        UpdateLabel(status);
    }

    /// <returns>Dans combien de temps le chronomètre changera.</returns>
    public TimeSpan UpdateClock() => Label.Clock.Update(_clock.GetLocalNow());

    [RelayCommand]
    private Task<Reply> ResetClockAsync() => SendClockAsync(Label.Clock.Reset(_clock.GetLocalNow()));

    [RelayCommand]
    private Task<Reply> UndoClockAsync() => SendClockAsync(Label.Clock.Undo(_clock.GetLocalNow()));

    /// <summary>Le service le garde, pour le retrouver si le PC s'éteint.</summary>
    private Task<Reply> SendClockAsync(DateTimeOffset start) => _desk.SendAsync(new Request { Kind = RequestKind.SetClock, ClockStart = start });

    private void UpdateLabel(ExamStatus? status)
    {
        // La date du fichier compte aussi : l'élève a pu enregistrer avec Ctrl et S.
        DateTimeOffset? saved = _savedAt > status?.LastSave || status?.LastSave is null ? _savedAt : status.LastSave;
        if (status?.SaveFailing == true)
        {
            Label.Warn("attention-encre", "Appeler le professeur");
        }
        else if (status is { InternetCut: false })
        {
            Label.Warn("ondes", "Débrancher l'appareil qui donne Internet");
        }
        else if (_clock.GetLocalNow() - (saved > _shownAt ? saved.Value : _shownAt) > SaveAlert)
        {
            Label.Warn("attention-encre", "Appuyer sur Ctrl et S pour enregistrer");
        }
        else if (_desk.ReadBattery() is { } charge && charge <= _settings.LowBatteryPercent)
        {
            Label.Warn("batterie", $"Batterie à {charge} % : brancher le PC");
        }
        else
        {
            Label.Ready(saved);
        }
    }

    private void UpdateWarning()
    {
        if (!_hasOffice)
        {
            (WarningTitle, WarningText) = ("LibreOffice n'est pas installé", "Aucune feuille ne s'ouvrira.");
            return;
        }

        CheckItem[] missing = [.. (Report?.Items ?? []).Where(i => i.State != CheckState.Ok && i.AidId is { } id && Selected.Mode.Allows(id))];
        WarningTitle = missing.Length switch
        {
            0 => null,
            1 => $"Une aide manque : {missing[0].Name}",
            _ => $"{missing.Length} aides manquent",
        };
        WarningText = missing.Length > 1 ? string.Join(", ", missing.Select(m => m.Name)) + ". Le reste fonctionne." : "Le reste fonctionne.";
    }

    private void SetStep(int current)
    {
        for (int i = 0; i < Steps.Count; i++)
        {
            Steps[i].IsDone = i < current;
            Steps[i].IsCurrent = i == current;
        }
    }

    /// <param name="isSentence">Faux après un nom : pas de majuscule au jour.</param>
    private static string Describe(DateTimeOffset now, bool isSentence = true)
    {
        DateTime day = now.LocalDateTime;
        string date = day.ToString(day.Day == 1 ? "dddd '1er' MMMM" : "dddd d MMMM", French);
        return $"{(isSentence ? char.ToUpper(date[0], French) : date[0])}{date[1..]}, {Time(now)}";
    }
}
