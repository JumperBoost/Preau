using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Preau.Core.Copies;
using Preau.Core.Link;
using Preau.Core.Settings;

namespace Preau.App.Desk;

/// <summary>L'espace d'un élève, dans son compte Windows : commencer un contrôle, relire ses copies, choisir sa police. Il n'y voit que ses affaires.</summary>
internal sealed partial class StudentFlow : PagedFlow
{
    private const int RecentCopies = 2;

    private readonly IDesk _desk;
    private readonly string _accountSid;
    private readonly TimeProvider _clock;
    private readonly CopiesPage _copies;
    private readonly DeparturePage _departure;
    private PreauSettings _settings = new();
    private Student? _student;
    private bool _isRefreshing;

    /// <param name="accountSid">Le compte Windows de la personne devant l'écran.</param>
    public StudentFlow(IDesk desk, string accountSid, TimeProvider clock)
    {
        _desk = desk;
        _accountSid = accountSid;
        _clock = clock;
        _copies = new CopiesPage("Mes copies", desk, () => _settings, () => _student is null ? [] : [_student], canErase: false);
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

    [ObservableProperty]
    public partial IReadOnlyList<CopyCard> Copies { get; private set; } = [];

    [ObservableProperty]
    public partial bool HasMoreCopies { get; private set; }

    [ObservableProperty]
    public partial bool HasNoCopies { get; private set; }

    /// <summary>« Corbeille, 2 copies », ou null si elle est vide.</summary>
    [ObservableProperty]
    public partial string? TrashText { get; private set; }

    public override async Task RefreshAsync()
    {
        if (!IsHome || _isRefreshing)
        {
            return;
        }

        _isRefreshing = true;
        Load();
        string[] ids = _student is null ? [] : [_student.Id];
        Task<(IReadOnlyList<StoredCopy> Kept, int Deleted)> stored = Task.Run(() => (_desk.ListCopies(ids), _desk.ListDeletedCopies(ids).Count));
        Reply status = await _desk.SendAsync(new Request { Kind = RequestKind.Status });
        CheckedText = status.Report is { } report ? Readiness.DescribeTime(report.Time, _clock.GetLocalNow()) : "";
        (IReadOnlyList<StoredCopy> kept, int deleted) = await stored;
        CopyCard[] copies = [.. kept.Select((c, i) => new CopyCard(c, _settings, i))];
        Copies = [.. copies.Take(RecentCopies)];
        HasMoreCopies = copies.Length > RecentCopies;
        HasNoCopies = HasStudent && copies.Length == 0;
        TrashText = CopiesPage.DescribeTrash(deleted);
        Status = Describe(status);
        _isRefreshing = false;
    }

    /// <summary>Gestion a pu changer les élèves ou les réglages pendant que cette fenêtre était ouverte.</summary>
    public void Load()
    {
        _settings = _desk.LoadSettings();
        _student = _settings.FindStudentOf(_accountSid);
        HasStudent = _student is not null;
        ShowLook(_student is null ? new Preferences() : _desk.LoadPreferences(_student.Id));
    }

    private void ShowLook(Preferences preferences) => Look = preferences.Appearance ?? _settings.Appearance;

    private Readiness Describe(Reply status)
    {
        Readiness readiness = Readiness.From(status, status.Report, _settings);
        if (!HasStudent && readiness.IsReady)
        {
            return new(false, "Ce compte n'est pas relié à un élève", "Demander à la personne qui s'occupe de ce PC. Un contrôle peut quand même commencer.");
        }

        return ReferenceEquals(readiness, Readiness.Ready) ? readiness with { Title = "Prêt pour un contrôle" } : readiness;
    }

    [RelayCommand]
    private Task LeaveAsync() => OpenAsync(_departure);

    [RelayCommand]
    private Task OpenLookAsync() => OpenAsync(new LookPage(
        "Mes préférences",
        "Elles servent ici et pendant un contrôle. Elles ne changent jamais la copie.",
        _desk,
        _student!.Id,
        () => _settings.Appearance,
        ShowLook));

    [RelayCommand]
    private Task OpenCopyAsync(CopyCard card) => OpenAsync(_copies, () => _copies.SelectAsync(card.Copy));

    [RelayCommand]
    private Task OpenCopiesAsync() => OpenAsync(_copies);

    [RelayCommand]
    private Task OpenTrashAsync() => OpenAsync(_copies, _copies.OpenTrashAsync);

    [RelayCommand]
    private void Manage() => _desk.StartManagement();
}
