using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Preau.Core.Copies;
using Preau.Core.Link;
using Preau.Core.Settings;

namespace Preau.App.Desk;

/// <summary>Préau dans la session habituelle de l'élève : commencer un contrôle, relire ses copies.</summary>
internal sealed partial class StudentFlow : ObservableObject
{
    private const int RecentCopies = 2;

    private readonly IDesk _desk;
    private readonly TimeProvider _clock;
    private readonly Action<Appearance> _applyAppearance;
    private PreauSettings _settings;
    private bool _isRefreshing;

    public StudentFlow(IDesk desk, PreauSettings settings, TimeProvider clock, Action<Appearance> applyAppearance)
    {
        _desk = desk;
        _settings = settings;
        _clock = clock;
        _applyAppearance = applyAppearance;
        Look = new LookEditor(() => _settings.Appearance, ChangeLook);
        Departure = new Departure(desk, settings.AccountName);
        Departure.Left += (_, _) => IsLeaving = false;
    }

    public LookEditor Look { get; }

    public Departure Departure { get; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsLoading))]
    public partial Readiness Status { get; private set; } = Readiness.Loading;

    public bool IsLoading => ReferenceEquals(Status, Readiness.Loading);

    [ObservableProperty]
    public partial string CheckedText { get; private set; } = "";

    [ObservableProperty]
    public partial IReadOnlyList<CopyCard> Copies { get; private set; } = [];

    [ObservableProperty]
    public partial bool HasMoreCopies { get; private set; }

    [ObservableProperty]
    public partial bool HasNoCopies { get; private set; }

    /// <summary>L'écran qui explique le passage à l'autre compte.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsHome))]
    public partial bool IsLeaving { get; private set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsHome))]
    public partial bool IsChangingLook { get; private set; }

    public bool IsHome => !IsLeaving && !IsChangingLook;

    [ObservableProperty]
    public partial string? Problem { get; private set; }

    public async Task RefreshAsync()
    {
        if (_isRefreshing)
        {
            return;
        }

        _isRefreshing = true;
        Task<IReadOnlyList<StoredCopy>> stored = Task.Run(_desk.ListCopies);
        Reply status = await _desk.SendAsync(new Request { Kind = RequestKind.Status });
        Readiness readiness = Readiness.From(status, status.Report, _settings);
        Status = readiness.IsReady && status.Report is not null ? readiness with { Title = "Prêt pour un contrôle" } : readiness;
        CheckedText = status.Report is { } report ? Readiness.DescribeTime(report.Time, _clock.GetLocalNow()) : "";
        CopyCard[] copies = [.. (await stored).Select((c, i) => new CopyCard(c, _settings, i))];
        Copies = [.. copies.Take(RecentCopies)];
        HasMoreCopies = copies.Length > RecentCopies;
        HasNoCopies = copies.Length == 0;
        _isRefreshing = false;
    }

    [RelayCommand]
    private void Leave()
    {
        Departure.Problem = null;
        IsLeaving = true;
    }

    [RelayCommand]
    private void OpenLook() => IsChangingLook = true;

    [RelayCommand]
    private void GoBack() => (IsLeaving, IsChangingLook) = (false, false);

    [RelayCommand]
    private void OpenCopy(CopyCard card) => _desk.OpenCopy(card.Copy.Folder);

    [RelayCommand]
    private void OpenCopies() => _desk.OpenAllCopies();

    [RelayCommand]
    private void Manage() => _desk.StartManagement();

    /// <summary>L'élève ne peut pas écrire les réglages : le service les garde pour lui.</summary>
    private async void ChangeLook(Appearance look)
    {
        _settings = _settings with { Appearance = look };
        _applyAppearance(look);
        Reply reply = await _desk.SendAsync(new Request { Kind = RequestKind.SetAppearance, Appearance = look });
        Problem = reply.Ok ? null : reply.Message;
    }
}
