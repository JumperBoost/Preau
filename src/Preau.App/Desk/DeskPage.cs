using CommunityToolkit.Mvvm.ComponentModel;

namespace Preau.App.Desk;

/// <summary>L'objet dessiné à droite d'une page.</summary>
internal sealed record TablePicture(string Name);

/// <summary>Une page de Gestion, avec un titre et une phrase.</summary>
internal abstract partial class DeskPage(string title, string text) : ObservableObject
{
    public string Title { get; } = title;

    [ObservableProperty]
    public partial string Text { get; protected set; } = text;

    /// <summary>La page n'a pas encore tout : elle le dit, plutôt que de rester vide.</summary>
    [ObservableProperty]
    public partial bool IsLoading { get; set; }

    /// <summary>Ce qui est posé à droite de la feuille : un dessin, la page elle-même, ou null si elle prend toute la place.</summary>
    public virtual object? Side => null;

    /// <summary>Appelé à chaque ouverture de la page.</summary>
    public virtual Task OpenAsync() => Task.CompletedTask;
}
