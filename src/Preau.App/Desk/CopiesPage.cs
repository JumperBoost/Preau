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
    public override object? Side => this;

    [ObservableProperty]
    public partial IReadOnlyList<CopyMonth> Months { get; private set; } = [];

    [ObservableProperty]
    public partial CopyCard? Selected { get; private set; }

    /// <summary>Ce qui vient de se passer avec la clé.</summary>
    [ObservableProperty]
    public partial string? Note { get; private set; }

    /// <summary>Plusieurs clés sont branchées : c'est à la personne de dire laquelle.</summary>
    [ObservableProperty]
    public partial IReadOnlyList<UsbKey> Keys { get; private set; } = [];

    /// <summary>Faux : la page dit à quoi elle servira, plutôt que de rester vide.</summary>
    [ObservableProperty]
    public partial bool IsEmpty { get; private set; }

    public override Task OpenAsync() => LoadAsync(null);

    public Task SelectAsync(string folder) => LoadAsync(folder);

    [RelayCommand]
    private void Select(CopyRow row)
    {
        foreach (CopyRow other in Months.SelectMany(m => m.Copies))
        {
            other.IsSelected = other == row;
        }

        Selected = row.Card;
        Note = null;
        Keys = [];
    }

    [RelayCommand]
    private void Open() => desk.OpenCopy(Selected!.Copy.Folder);

    [RelayCommand]
    private async Task DeliverAsync()
    {
        IReadOnlyList<UsbKey> keys = await desk.ListKeysAsync();
        if (keys.Count == 1)
        {
            await DeliverToAsync(keys[0]);
            return;
        }

        Keys = keys;
        Note = keys.Count == 0 ? "Brancher une clé, puis recommencer." : "Plusieurs clés sont branchées. Choisir la bonne.";
    }

    [RelayCommand]
    private async Task DeliverToAsync(UsbKey key)
    {
        CopyCard card = Selected!;
        Keys = [];
        Note = "Copie en cours, ne pas retirer la clé.";
        DeliveryResult result = await desk.DeliverAsync(key, card.Copy, settings().StudentName);
        if (result.Succeeded)
        {
            await LoadAsync(card.Copy.Folder);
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

    private async Task LoadAsync(string? folder)
    {
        PreauSettings current = settings();
        IReadOnlyList<StoredCopy> copies = await Task.Run(desk.ListCopies);
        CopyRow[] rows = [.. copies.Select((c, i) => new CopyRow(new CopyCard(c, current, i)))];
        Months = [.. rows.GroupBy(r => r.Card.Month).Select(g => new CopyMonth(g.Key, [.. g]))];
        IsEmpty = rows.Length == 0;
        Selected = null;
        Note = null;
        Keys = [];
        if ((rows.FirstOrDefault(r => r.Card.Copy.Folder == folder) ?? rows.FirstOrDefault()) is { } row)
        {
            Select(row);
        }
    }
}
