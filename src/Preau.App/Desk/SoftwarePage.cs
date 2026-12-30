using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Preau.Core.Aids;
using Preau.Core.Checks;
using Preau.Core.Link;
using Preau.Core.Settings;

namespace Preau.App.Desk;

internal sealed record SoftwareLine(string Name, string? Detail = null);

/// <summary>Un logiciel que la vérification n'a pas trouvé comme prévu.</summary>
internal sealed record SoftwareProblem(string Title, string Text);

internal sealed partial class SoftwarePage(IDesk desk, Func<PreauSettings> settings, Func<AidCatalog> catalog, Func<HealthReport?> report)
    : DeskPage("Logiciels", "Pendant un contrôle, seuls ces logiciels s'ouvrent.")
{
    private const int Shown = 5;

    public override double SheetWidth => 900;

    public override string Picture => "table-logiciels";

    public IReadOnlyList<SoftwareLine> Blocked { get; } =
        [new("Tout le reste"), new("PowerShell"), new("Invite de commandes"), new("Gestionnaire des tâches"), new("Bloc-notes et Paint")];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Visible), nameof(MoreText), nameof(Count))]
    public partial IReadOnlyList<SoftwareLine> Allowed { get; private set; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Visible), nameof(MoreText))]
    public partial bool IsExpanded { get; private set; }

    [ObservableProperty]
    public partial IReadOnlyList<SoftwareProblem> Problems { get; private set; } = [];

    [ObservableProperty]
    public partial string CopyLabel { get; private set; } = "Copier le rapport";

    public string Count => $"{Allowed.Count} autorisés";

    public IReadOnlyList<SoftwareLine> Visible => IsExpanded ? Allowed : [.. Allowed.Take(Shown)];

    public string? MoreText => IsExpanded || Allowed.Count <= Shown ? null
        : Allowed.Count == Shown + 1 ? "Voir le dernier" : $"Voir les {Allowed.Count - Shown} autres";

    public override Task OpenAsync()
    {
        Load();
        IsExpanded = false;
        CopyLabel = "Copier le rapport";
        return Task.CompletedTask;
    }

    /// <summary>Aussi utilisé par l'accueil, pour le nombre dans la marge.</summary>
    public void Load()
    {
        AidCatalog aids = catalog();
        HashSet<string> used = [.. settings().Modes.SelectMany(m => m.Aids)];
        Allowed =
        [
            .. desk.Software.Allowed.Where(s => desk.IsInstalled(s.Paths)).Select(s => new SoftwareLine(s.Name)),
            .. aids.All.Where(a => a.Kind == AidKind.Program && used.Contains(a.Id) && desk.IsInstalled(a.Paths)).Select(a => new SoftwareLine(a.Name, a.Description)),
            new SoftwareLine("Menu Démarrer et recherche"),
        ];
        Problems =
        [
            .. (report()?.Items ?? []).Where(i => i.State is CheckState.Blocked or CheckState.Open or CheckState.Failed).Select(i => i.State switch
            {
                CheckState.Blocked => new SoftwareProblem($"{i.Name} ne s'ouvre plus", "Windows a sans doute changé. Le reste fonctionne."),
                CheckState.Open => new SoftwareProblem($"{i.Name} n'est plus bloqué par Windows", "Préau le ferme lui-même s'il s'ouvre pendant un contrôle."),
                _ => new SoftwareProblem($"{i.Name} : vérification impossible", i.Detail ?? "Réessayer plus tard."),
            }),
        ];
    }

    [RelayCommand]
    private void Expand() => IsExpanded = true;

    [RelayCommand]
    private async Task CopyReportAsync()
    {
        await desk.CopyTextAsync(report()?.ToText() ?? "Préau n'a pas encore fait de vérification.");
        CopyLabel = "Rapport copié";
    }
}
