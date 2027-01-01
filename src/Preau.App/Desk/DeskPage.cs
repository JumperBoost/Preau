using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace Preau.App.Desk;

/// <summary>L'objet dessiné à droite d'une page.</summary>
internal sealed record TablePicture(string Name);

/// <summary>Une page de Gestion ou de l'espace d'un élève, avec un titre et une phrase.</summary>
internal abstract partial class DeskPage(string title, string text) : ObservableObject
{
    [ObservableProperty]
    public partial string Title { get; protected set; } = title;

    [ObservableProperty]
    public partial string Text { get; protected set; } = text;

    /// <summary>La page d'où elle vient, le plus souvent l'accueil.</summary>
    [ObservableProperty]
    public partial IRelayCommand? Back { get; private set; }

    [ObservableProperty]
    public partial string BackText { get; private set; } = "";

    /// <summary>La page n'a pas encore tout : elle le dit, plutôt que de rester vide.</summary>
    [ObservableProperty]
    public partial bool IsLoading { get; set; }

    /// <summary>Ce qui est posé à droite de la feuille : un dessin, la page elle-même, ou null si elle prend toute la place.</summary>
    public virtual object? Side => null;

    /// <summary>La page de l'aide qui en parle, ou null pour la première.</summary>
    public virtual string? Help => null;

    /// <summary>Appelé à chaque ouverture de la page.</summary>
    public virtual Task OpenAsync() => Task.CompletedTask;

    public void Place(IRelayCommand back, string text) => (Back, BackText) = (back, text);
}
