using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Preau.Core.Copies;
using Preau.Core.Settings;

namespace Preau.App.Desk;

internal sealed record CopyMonth(string Name, IReadOnlyList<CopyRow> Copies);

internal sealed partial class CopyRow(CopyCard card) : ObservableObject
{
    public CopyCard Card { get; } = card;

    [ObservableProperty]
    public partial bool IsSelected { get; set; }
}

internal sealed partial class CopiesPage(IDesk desk, Func<PreauSettings> settings)
    : DeskPage("Copies", "Elles restent sur ce PC, même après la copie sur une clé.")
{
    public override double SheetWidth => 800;

    [ObservableProperty]
    public partial IReadOnlyList<CopyMonth> Months { get; private set; } = [];

    [ObservableProperty]
    public partial CopyCard? Selected { get; private set; }

    /// <summary>Ce qui vient de se passer avec la clé.</summary>
    [ObservableProperty]
    public partial string? Note { get; private set; }

    public override Task OpenAsync()
    {
        Load(null);
        return Task.CompletedTask;
    }

    public void Select(string folder) => Load(folder);

    [RelayCommand]
    private void Select(CopyRow row)
    {
        foreach (CopyRow other in Months.SelectMany(m => m.Copies))
        {
            other.IsSelected = other == row;
        }

        Selected = row.Card;
        Note = null;
    }

    [RelayCommand]
    private void Open() => desk.OpenCopy(Selected!.Copy.Folder);

    [RelayCommand]
    private async Task DeliverAsync()
    {
        CopyCard card = Selected!;
        if (desk.FindKey() is not { } key)
        {
            Note = "Brancher une clé, puis recommencer.";
            return;
        }

        Note = "Copie en cours, ne pas retirer la clé.";
        DeliveryResult result = await desk.DeliverAsync(key, card.Copy, settings().StudentName);
        if (result.Succeeded)
        {
            Load(card.Copy.Folder);
        }

        Note = result.Problem switch
        {
            DeliveryProblem.None => "Copiée et relue. La clé peut être retirée.",
            DeliveryProblem.KeyFull => "La clé est pleine.",
            DeliveryProblem.KeyRemoved => "La clé a été retirée trop tôt.",
            DeliveryProblem.KeyProtected => "La clé est protégée en écriture.",
            _ => "La copie n'est pas arrivée sur la clé.",
        };
    }

    private void Load(string? folder)
    {
        PreauSettings current = settings();
        CopyRow[] rows = [.. desk.ListCopies().Select((c, i) => new CopyRow(new CopyCard(c, current, i)))];
        Months = [.. rows.GroupBy(r => r.Card.Month).Select(g => new CopyMonth(g.Key, [.. g]))];
        Selected = null;
        Note = null;
        if ((rows.FirstOrDefault(r => r.Card.Copy.Folder == folder) ?? rows.FirstOrDefault()) is { } row)
        {
            Select(row);
        }
        else
        {
            Text = "Aucune copie pour l'instant. Elles arriveront ici après chaque contrôle.";
        }
    }
}
