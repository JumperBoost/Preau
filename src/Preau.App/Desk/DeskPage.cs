using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace Preau.App.Desk;

/// <summary>L'objet dessiné à droite d'une page.</summary>
internal sealed record TablePicture(string Name);

/// <summary>Une page de Gestion ou de l'espace d'un élève, avec un titre et une phrase.</summary>
internal abstract partial class DeskPage(string title, string text) : ObservableObject
{
    public string Title { get; } = title;

    [ObservableProperty]
    public partial string Text { get; protected set; } = text;

    /// <summary>D'où vient cette page, écrit au-dessus du titre.</summary>
    public string Owner { get; private set; } = "";

    /// <summary>Le retour à l'accueil d'où elle vient.</summary>
    public IRelayCommand? Back { get; private set; }

    /// <summary>La page n'a pas encore tout : elle le dit, plutôt que de rester vide.</summary>
    [ObservableProperty]
    public partial bool IsLoading { get; set; }

    /// <summary>Ce qui est posé à droite de la feuille : un dessin, la page elle-même, ou null si elle prend toute la place.</summary>
    public virtual object? Side => null;

    /// <summary>Appelé à chaque ouverture de la page.</summary>
    public virtual Task OpenAsync() => Task.CompletedTask;

    public void Place(string owner, IRelayCommand back) => (Owner, Back) = (owner, back);
}
