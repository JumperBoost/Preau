using CommunityToolkit.Mvvm.ComponentModel;

namespace Preau.App.Sheets;

/// <summary>
/// Une feuille posée sur la table, qui change au fil des étapes : installation, retrait.
/// Les étapes disent quoi écrire ; <see cref="SheetView"/> le dessine.
/// </summary>
internal abstract partial class SheetFlow : ObservableObject
{
    /// <summary>Vide : pas de colonne d'étapes, la feuille est à gauche.</summary>
    public virtual IReadOnlyList<SheetStep> Steps => [];

    public abstract string TablePicture { get; }

    public bool HasSteps => Steps.Count > 0;

    /// <summary>« Étape 2 sur 4, Trousse » : remplace la colonne quand la fenêtre est étroite.</summary>
    [ObservableProperty]
    public partial string? StepText { get; private set; }

    [ObservableProperty]
    public partial string Title { get; protected set; } = "";

    [ObservableProperty]
    public partial string Text { get; protected set; } = "";

    [ObservableProperty]
    public partial IReadOnlyList<SheetRow> Rows { get; protected set; } = [];

    /// <summary>Une phrase surlignée sous les lignes.</summary>
    [ObservableProperty]
    public partial string? Note { get; protected set; }

    [ObservableProperty]
    public partial IReadOnlyList<SheetButton> Buttons { get; protected set; } = [];

    /// <summary>La fenêtre se ferme.</summary>
    public event EventHandler? Finished;

    /// <summary>Faux pendant une opération qu'il ne faut pas interrompre.</summary>
    public bool CanLeave { get; protected set; } = true;

    protected Task FinishAsync()
    {
        Finished?.Invoke(this, EventArgs.Empty);
        return Task.CompletedTask;
    }

    protected void SetStep(int current)
    {
        for (int i = 0; i < Steps.Count; i++)
        {
            Steps[i].IsDone = i < current;
            Steps[i].IsCurrent = i == current;
        }

        StepText = $"Étape {Steps[current].Number} sur {Steps.Count}, {Steps[current].Name}";
    }

    /// <summary>Le premier écran, avant même de savoir quoi dire : une fenêtre vide ferait croire à une panne.</summary>
    protected void ShowWaiting(string title, string text) => Show(title, text, []);

    protected void Show(string title, string text, IReadOnlyList<SheetRow> rows, params SheetButton[] buttons)
    {
        Title = title;
        Text = text;
        Rows = rows;
        Note = null;
        Buttons = buttons;
    }
}
