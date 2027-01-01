using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Preau.Core.Settings;

namespace Preau.App.Desk;

/// <summary>Un accueil et ses pages : Gestion, ou l'espace d'un élève.</summary>
internal abstract partial class PagedFlow : ObservableObject
{
    private static readonly TimeSpan Patience = TimeSpan.FromMilliseconds(150);

    /// <summary>Null : l'accueil.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsHome))]
    public partial DeskPage? Page { get; private set; }

    public bool IsHome => Page is null;

    /// <summary>La police, l'espacement et le thème de ses pages.</summary>
    [ObservableProperty]
    public partial Appearance Look { get; protected set; } = new();

    /// <summary>À l'ouverture, puis toutes les quelques secondes.</summary>
    public abstract Task RefreshAsync();

    [RelayCommand]
    private async Task GoHomeAsync()
    {
        Page = null;
        await RefreshAsync();
    }

    /// <summary>La page s'ouvre tout de suite. Si son contenu tarde, elle le dit.</summary>
    protected Task OpenAsync(DeskPage page) => OpenAsync(page, page.OpenAsync);

    protected Task OpenAsync(DeskPage page, Func<Task> load)
    {
        page.Place(GoHomeCommand, "Retour à l'accueil");
        return ShowAsync(page, load);
    }

    /// <summary>Une page qui s'ouvre depuis une autre, et y revient.</summary>
    protected Task OpenAsync(DeskPage page, IRelayCommand back, string backText)
    {
        page.Place(back, backText);
        return ShowAsync(page, page.OpenAsync);
    }

    private async Task ShowAsync(DeskPage page, Func<Task> load)
    {
        Task opening = load();
        await opening.WaitAsync(Patience).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing | ConfigureAwaitOptions.ContinueOnCapturedContext);
        if (!opening.IsCompleted)
        {
            page.IsLoading = true;
            Page = page;
        }

        await opening;
        page.IsLoading = false;
        Page = page;
    }

    protected void ClosePage() => Page = null;
}
