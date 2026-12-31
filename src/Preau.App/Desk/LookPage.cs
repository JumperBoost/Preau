using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Preau.Core.Settings;

namespace Preau.App.Desk;

/// <summary>Les préférences d'un élève : police, espacement, thème et chronomètre.</summary>
internal sealed partial class LookPage : DeskPage
{
    private readonly Func<Preferences> _preferences;
    private readonly Func<Preferences, Task<string?>> _save;

    /// <param name="save">Garde les préférences. Rend une phrase si elles n'ont pas pu être gardées.</param>
    public LookPage(Func<Appearance> usual, Func<Preferences> preferences, Func<Preferences, Task<string?>> save)
        : base("Préférences", "Elles suivent l'élève ici et pendant un contrôle. Elles ne changent jamais la copie.")
    {
        _preferences = preferences;
        _save = save;
        Look = new LookEditor(() => preferences().Appearance ?? usual(), look => Change(preferences() with { Appearance = look }));
    }

    public override object? Side { get; } = new TablePicture("table-reglages");

    public LookEditor Look { get; }

    public bool ShowsMinutes => _preferences().Clock == ClockDisplay.Minutes;

    public bool ShowsSeconds => _preferences().Clock == ClockDisplay.MinutesAndSeconds;

    public bool HidesClock => _preferences().Clock == ClockDisplay.Hidden;

    [ObservableProperty]
    public partial string? Problem { get; private set; }

    public override Task OpenAsync()
    {
        Problem = null;
        Look.Reload();
        OnPropertyChanged("");
        return Task.CompletedTask;
    }

    [RelayCommand]
    private void SetClock(ClockDisplay clock) => Change(_preferences() with { Clock = clock });

    private async void Change(Preferences changed)
    {
        Task<string?> saving = _save(changed);
        OnPropertyChanged("");
        Problem = await saving;
    }
}
