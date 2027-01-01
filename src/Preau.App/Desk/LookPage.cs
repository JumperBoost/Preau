using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Preau.Core.Link;
using Preau.Core.Settings;

namespace Preau.App.Desk;

/// <summary>Les préférences d'un élève : police, espacement, thème et chronomètre.</summary>
internal sealed partial class LookPage : DeskPage
{
    private readonly IDesk _desk;
    private readonly string _studentId;
    private readonly Action<Preferences>? _changed;
    private Preferences _preferences = new();

    /// <param name="usual">L'aspect de ceux qui n'ont rien choisi.</param>
    /// <param name="changed">Appelé à chaque choix, avant qu'il ne soit gardé.</param>
    public LookPage(string title, string text, IDesk desk, string studentId, Func<Appearance> usual, Action<Preferences>? changed = null)
        : base(title, text)
    {
        _desk = desk;
        _studentId = studentId;
        _changed = changed;
        Look = new LookEditor(() => _preferences.Appearance ?? usual(), look => Change(_preferences with { Appearance = look }));
    }

    public override string? Help => "preferences";

    public override object? Side { get; } = new TablePicture("table-reglages");

    public LookEditor Look { get; }

    public bool ShowsMinutes => _preferences.Clock == ClockDisplay.Minutes;

    public bool ShowsSeconds => _preferences.Clock == ClockDisplay.MinutesAndSeconds;

    public bool HidesClock => _preferences.Clock == ClockDisplay.Hidden;

    [ObservableProperty]
    public partial string? Problem { get; private set; }

    public override Task OpenAsync()
    {
        _preferences = _desk.LoadPreferences(_studentId);
        Problem = null;
        Look.Reload();
        OnPropertyChanged("");
        return Task.CompletedTask;
    }

    [RelayCommand]
    private void SetClock(ClockDisplay clock) => Change(_preferences with { Clock = clock });

    /// <summary>L'élève ne peut pas écrire dans les fichiers de Préau : le service les garde pour lui.</summary>
    private async void Change(Preferences changed)
    {
        _preferences = changed;
        _changed?.Invoke(changed);
        OnPropertyChanged("");
        Reply reply = await _desk.SendAsync(new Request { Kind = RequestKind.SetPreferences, StudentId = _studentId, Preferences = changed });
        Problem = reply.Ok ? null : reply.Message;
    }
}
