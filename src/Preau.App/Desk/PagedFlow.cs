using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace Preau.App.Desk;

/// <summary>Un accueil et ses pages : Gestion, ou l'espace d'un élève.</summary>
/// <param name="owner">Écrit en petit au-dessus du titre de chaque page.</param>
internal abstract partial class PagedFlow(string owner) : ObservableObject
{
    private static readonly TimeSpan Patience = TimeSpan.FromMilliseconds(150);

    /// <summary>Null : l'accueil.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsHome))]
    public partial DeskPage? Page { get; private set; }

    public bool IsHome => Page is null;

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

    protected async Task OpenAsync(DeskPage page, Func<Task> load)
    {
        page.Place(owner, GoHomeCommand);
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
