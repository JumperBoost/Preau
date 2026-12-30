using CommunityToolkit.Mvvm.ComponentModel;

namespace Preau.App.Desk;

/// <summary>Une page de Gestion, avec un titre et une phrase.</summary>
internal abstract partial class DeskPage(string title, string text) : ObservableObject
{
    public string Title { get; } = title;

    [ObservableProperty]
    public partial string Text { get; protected set; } = text;

    public virtual double SheetWidth => 860;

    /// <summary>L'objet posé à droite, ou null si la page prend toute la table.</summary>
    public virtual string? Picture => null;

    /// <summary>Appelé à chaque ouverture de la page.</summary>
    public virtual Task OpenAsync() => Task.CompletedTask;
}
