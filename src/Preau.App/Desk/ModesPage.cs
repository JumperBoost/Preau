using Avalonia.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Preau.Core.Aids;
using Preau.Core.Checks;
using Preau.Core.Settings;

namespace Preau.App.Desk;

internal sealed partial class ModeCell(bool isAllowed, string label, Action<bool> change) : ObservableObject
{
    /// <summary>« Grammalecte, mode Maths », pour les lecteurs d'écran.</summary>
    public string Label { get; } = label;

    [ObservableProperty]
    public partial bool IsAllowed { get; set; } = isAllowed;

    partial void OnIsAllowedChanged(bool value) => change(value);
}

internal sealed record ModeLine(string Name, string Description, IReadOnlyList<ModeCell> Cells);

internal sealed record ModeColumn(ExamMode Mode, IBrush Color);

/// <summary>Le nom, la phrase et la couleur d'un mode, en cours de changement.</summary>
internal sealed partial class ModeEditor(ExamMode mode, bool isNew, bool canDelete) : ObservableObject
{
    public static IReadOnlyList<ColorChoice> Palette { get; } =
        [new("#0E7C66", "Vert"), new("#B4530A", "Orange"), new("#2A4FC4", "Bleu"), new("#7A3E9D", "Violet"), new("#A62B4E", "Framboise"), new("#4A5470", "Gris")];

    public ExamMode Mode { get; } = mode;

    public string Heading { get; } = isNew ? "Un nouveau mode" : "Changer ce mode";

    public bool CanDelete { get; } = canDelete;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanSave))]
    public partial string Name { get; set; } = mode.Name;

    [ObservableProperty]
    public partial string Description { get; set; } = mode.Description;

    [ObservableProperty]
    public partial ColorChoice? Color { get; set; } = Palette.FirstOrDefault(c => c.Hex == mode.Color);

    public bool CanSave => !string.IsNullOrWhiteSpace(Name);
}

internal sealed record ColorChoice(string Hex, string Name)
{
    public IBrush Brush => Colors.Of(Hex);
}

internal sealed partial class ModesPage(Func<PreauSettings> settings, Action<PreauSettings> save, Func<AidCatalog> catalog, Func<HealthReport?> report)
    : DeskPage("Modes", "Cocher ce que chaque mode permet.")
{
    private const int MaximumModes = 4; // Au-delà, l'écran de choix de l'élève devient une liste à lire.

    public override string? Help => "modes";

    public override object? Side { get; } = new TablePicture("table-modes");

    /// <summary>Ce qui met un « ! » sur un mode.</summary>
    [ObservableProperty]
    public partial IReadOnlyList<AidProblem> Problems { get; private set; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasRoom))]
    public partial IReadOnlyList<ModeColumn> Columns { get; private set; } = [];

    [ObservableProperty]
    public partial IReadOnlyList<ModeLine> Lines { get; private set; } = [];

    [ObservableProperty]
    public partial ModeEditor? Editor { get; private set; }

    /// <summary>Une aide cochée peut corriger l'orthographe d'un mode sans correcteur.</summary>
    [ObservableProperty]
    public partial string? Warning { get; private set; }

    [ObservableProperty]
    public partial bool CanAdd { get; private set; }

    /// <summary>À quatre modes, il n'y a plus la place d'expliquer chaque aide.</summary>
    public bool HasRoom => Columns.Count < MaximumModes;

    public override Task OpenAsync()
    {
        Editor = null;
        Load();
        return Task.CompletedTask;
    }

    [RelayCommand]
    private void Add() => Editor = new ModeEditor(new ExamMode { Id = NewId(), Name = "", Color = "#7A3E9D" }, isNew: true, canDelete: false);

    [RelayCommand]
    private void Edit(ModeColumn column) => Editor = new ModeEditor(column.Mode, isNew: false, canDelete: settings().Modes.Count > 1);

    [RelayCommand]
    private void Cancel() => Editor = null;

    [RelayCommand]
    private void Save()
    {
        if (Editor is not { CanSave: true } editor)
        {
            return;
        }

        ExamMode changed = editor.Mode with
        {
            Name = editor.Name.Trim(),
            Description = editor.Description.Trim(),
            Color = editor.Color?.Hex ?? editor.Mode.Color,
        };
        IReadOnlyList<ExamMode> modes = settings().Modes;
        Apply(modes.Any(m => m.Id == changed.Id) ? [.. modes.Select(m => m.Id == changed.Id ? changed : m)] : [.. modes, changed]);
        Editor = null;
        Load();
    }

    [RelayCommand]
    private void Delete()
    {
        Apply([.. settings().Modes.Where(m => m.Id != Editor!.Mode.Id)]);
        Editor = null;
        Load();
    }

    private void Load()
    {
        IReadOnlyList<ExamMode> modes = settings().Modes;
        Problems = AidProblem.List(report(), settings());
        Columns = [.. modes.Select(m => new ModeColumn(m, Colors.Of(m.Color)))];
        Lines =
        [
            .. catalog().All.Select(aid => new ModeLine(
                aid.Name,
                aid.Description.Split(',')[0],
                [.. modes.Select(m => new ModeCell(m.Allows(aid.Id), $"{aid.Name}, mode {m.Name}", isAllowed => Change(m.Id, aid.Id, isAllowed)))])),
        ];
        CanAdd = modes.Count < MaximumModes;
        UpdateWarning();
    }

    private void Change(string modeId, string aidId, bool isAllowed)
    {
        Apply(
        [
            .. settings().Modes.Select(m => m.Id != modeId ? m : m with
            {
                Aids = isAllowed ? [.. m.Aids.Where(a => a != aidId), aidId] : [.. m.Aids.Where(a => a != aidId)],
            }),
        ]);
        UpdateWarning();
    }

    private void Apply(IReadOnlyList<ExamMode> modes) => save(settings() with { Modes = modes });

    private void UpdateWarning()
    {
        (ExamMode Mode, Aid Aid)? leak = settings().Modes
            .SelectMany(m => m.FindSpellingLeaks(catalog()).Select(a => ((ExamMode, Aid)?)(m, a)))
            .FirstOrDefault();
        Warning = leak is { } found ? $"{found.Aid.Name} peut corriger l'orthographe en mode {found.Mode.Name}." : null;
    }

    private string NewId()
    {
        for (int n = 1; ; n++)
        {
            string id = $"mode-{n}";
            if (settings().FindMode(id) is null)
            {
                return id;
            }
        }
    }
}
