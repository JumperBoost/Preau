using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Preau.Core.Copies;
using Preau.Core.Link;
using Preau.Core.Settings;

namespace Preau.App.Desk;

/// <summary>
/// L'espace d'un élève : commencer un contrôle, relire ses copies, choisir sa police. Dans sa session habituelle, il n'y voit que
/// ses affaires. Un administrateur, depuis Gestion, peut y voir celles de chaque élève.
/// </summary>
internal sealed partial class StudentFlow : PagedFlow
{
    private const int RecentCopies = 2;

    private readonly IDesk _desk;
    private readonly string? _accountSid;
    private readonly TimeProvider _clock;
    private readonly Action<Appearance>? _applyAppearance;
    private readonly CopiesPage _copies;
    private readonly LookPage _look;
    private readonly DeparturePage _departure;
    private PreauSettings _settings = new();
    private Preferences _preferences = new();
    private Student? _student;
    private Appearance? _shown;
    private bool _isRefreshing;

    /// <param name="accountSid">Le compte Windows de l'élève. Null : tous les élèves, pour un administrateur.</param>
    /// <param name="applyAppearance">Change l'aspect de la fenêtre. Null dans Gestion, qui garde le sien.</param>
    public StudentFlow(IDesk desk, string? accountSid, TimeProvider clock, Action<Appearance>? applyAppearance)
        : base("Préau")
    {
        _desk = desk;
        _accountSid = accountSid;
        _clock = clock;
        _applyAppearance = applyAppearance;
        _copies = new CopiesPage(desk, () => _settings, () => _student is null ? [] : [_student], hasTrash: false);
        _look = new LookPage(() => _settings.Appearance, () => _preferences, SavePreferencesAsync);
        Departure departure = new(desk, () => _settings.AccountName, () => _student?.Id);
        departure.Left += (_, _) => ClosePage();
        _departure = new DeparturePage(departure);
        Load();
    }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsLoading), nameof(ShowsCopies))]
    public partial Readiness Status { get; private set; } = Readiness.Loading;

    public bool IsLoading => ReferenceEquals(Status, Readiness.Loading);

    [ObservableProperty]
    public partial string CheckedText { get; private set; } = "";

    /// <summary>Faux : aucun élève n'est relié à ce compte Windows.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowsCopies))]
    public partial bool HasStudent { get; private set; }

    public bool ShowsCopies => HasStudent && !IsLoading;

    /// <summary>Le lien vers Gestion. Inutile à un administrateur, qui a un onglet.</summary>
    public bool ShowsManagement { get; init; } = true;

    /// <summary>Les élèves entre lesquels un administrateur choisit. Vide s'il n'y en a qu'un.</summary>
    [ObservableProperty]
    public partial IReadOnlyList<StudentFilter> Students { get; private set; } = [];

    [ObservableProperty]
    public partial string CopiesTitle { get; private set; } = "Mes copies";

    [ObservableProperty]
    public partial IReadOnlyList<CopyCard> Copies { get; private set; } = [];

    [ObservableProperty]
    public partial bool HasMoreCopies { get; private set; }

    [ObservableProperty]
    public partial bool HasNoCopies { get; private set; }

    public override async Task RefreshAsync()
    {
        if (!IsHome || _isRefreshing)
        {
            return;
        }

        _isRefreshing = true;
        Load();
        string[] ids = _student is null ? [] : [_student.Id];
        Task<IReadOnlyList<StoredCopy>> stored = Task.Run(() => _desk.ListCopies(ids));
        Reply status = await _desk.SendAsync(new Request { Kind = RequestKind.Status });
        CheckedText = status.Report is { } report ? Readiness.DescribeTime(report.Time, _clock.GetLocalNow()) : "";
        CopyCard[] copies = [.. (await stored).Select((c, i) => new CopyCard(c, _settings, i))];
        Copies = [.. copies.Take(RecentCopies)];
        HasMoreCopies = copies.Length > RecentCopies;
        HasNoCopies = HasStudent && copies.Length == 0;
        Status = Describe(status);
        _isRefreshing = false;
    }

    private Readiness Describe(Reply status)
    {
        Readiness readiness = Readiness.From(status, status.Report, _settings);
        if (!HasStudent && readiness.IsReady)
        {
            return new(false, "Ce compte n'est pas relié à un élève", "Un adulte peut le faire dans Gestion, page Élèves. Un contrôle peut quand même commencer.");
        }

        return ReferenceEquals(readiness, Readiness.Ready) ? readiness with { Title = "Prêt pour un contrôle" } : readiness;
    }

    /// <summary>Gestion a pu changer les élèves ou les réglages pendant que cette fenêtre était ouverte.</summary>
    private void Load()
    {
        _settings = _desk.LoadSettings();
        IReadOnlyList<Student> all = _settings.ActiveStudents;
        Use(_accountSid is null ? all.FirstOrDefault(s => s.Id == _student?.Id) ?? all[0] : _settings.FindStudentOf(_accountSid));
        Students = _accountSid is null && all.Count > 1 ? [.. all.Select(s => new StudentFilter(s.Id, s.Label, s.Id == _student?.Id))] : [];
        CopiesTitle = _accountSid is null ? "Ses copies" : "Mes copies";
    }

    private void Use(Student? student)
    {
        _student = student;
        HasStudent = student is not null;
        _preferences = student is null ? new Preferences() : _desk.LoadPreferences(student.Id);
        ShowLook();
    }

    private void ShowLook()
    {
        Appearance look = _preferences.Appearance ?? _settings.Appearance;
        if (look != _shown)
        {
            _shown = look;
            _applyAppearance?.Invoke(look);
        }
    }

    [RelayCommand]
    private Task ChooseStudentAsync(StudentFilter choice)
    {
        Use(_settings.FindStudent(choice.StudentId));
        return RefreshAsync();
    }

    [RelayCommand]
    private Task LeaveAsync() => OpenAsync(_departure);

    [RelayCommand]
    private Task OpenLookAsync() => OpenAsync(_look);

    [RelayCommand]
    private Task OpenCopyAsync(CopyCard card) => OpenAsync(_copies, () => _copies.SelectAsync(card.Copy));

    [RelayCommand]
    private Task OpenCopiesAsync() => OpenAsync(_copies);

    [RelayCommand]
    private void Manage() => _desk.StartManagement();

    /// <summary>L'élève ne peut pas écrire dans les fichiers de Préau : le service les garde pour lui.</summary>
    private async Task<string?> SavePreferencesAsync(Preferences changed)
    {
        _preferences = changed;
        ShowLook();
        Reply reply = await _desk.SendAsync(new Request { Kind = RequestKind.SetPreferences, StudentId = _student!.Id, Preferences = changed });
        return reply.Ok ? null : reply.Message;
    }
}
