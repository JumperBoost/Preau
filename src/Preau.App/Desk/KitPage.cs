using Avalonia.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Preau.App.Kit;
using Preau.Core.Aids;
using Preau.Core.Link;
using Preau.Core.Settings;

namespace Preau.App.Desk;

/// <summary>L'initiale d'un mode, en couleur si l'aide y est permise.</summary>
internal sealed record ModeChip(string Initial, string Name, IBrush Color, bool IsAllowed);

internal sealed partial class KitItem(string id, string name, string description, string picture, IReadOnlyList<ModeChip> chips, KitAction action, bool isReady, bool isCustom = false) : ObservableObject
{
    public string Id { get; } = id;

    public string Name { get; } = name;

    public string Picture { get; } = picture;

    public IReadOnlyList<ModeChip> Chips { get; } = chips;

    public KitAction Action { get; } = action;

    public string ActionLabel => Action switch
    {
        KitAction.Install => "Installer",
        KitAction.ChooseFile => "Choisir",
        KitAction.OpenSite => "Voir le site",
        _ => "Paramètres",
    };

    /// <summary>Ajoutée par l'administrateur, qui peut donc l'enlever.</summary>
    public bool IsCustom { get; } = isCustom;

    /// <summary>« Installer, Grammalecte », pour les lecteurs d'écran.</summary>
    public string SpokenAction => $"{ActionLabel}, {Name}";

    public bool IsMissing => !isReady && Action != KitAction.None;

    /// <summary>L'administrateur a fourni ce fichier : lui seul peut donner une version plus récente.</summary>
    public bool CanReplace => isReady && !IsCustom && Action == KitAction.ChooseFile;

    [ObservableProperty]
    public partial string Description { get; set; } = description;

    [ObservableProperty]
    public partial bool IsBusy { get; set; }
}

/// <summary>Une aide que l'administrateur ajoute lui-même.</summary>
internal sealed partial class AidEditor(string file) : ObservableObject
{
    public string File { get; } = file;

    public string FileName => Path.GetFileName(File);

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanSave))]
    public partial string Name { get; set; } = Path.GetFileNameWithoutExtension(file);

    [ObservableProperty]
    public partial string Description { get; set; } = "";

    public bool CanSave => !string.IsNullOrWhiteSpace(Name);
}

internal sealed partial class KitPage(IDesk desk, IKit kit, Func<PreauSettings> settings, Action<PreauSettings> save, Func<AidCatalog> catalog)
    : DeskPage("La trousse", "Toutes les aides, et les modes qui les utilisent.")
{
    private static readonly HashSet<string> Drawn =
        ["correcteur", "grammalecte", "pdf", "lecture-vocale", "loupe", "cartable-fantastique", "calculatrice", "geogebra"];

    [ObservableProperty]
    public partial IReadOnlyList<ModeChip> Legend { get; private set; } = [];

    [ObservableProperty]
    public partial IReadOnlyList<KitItem> Items { get; private set; } = [];

    [ObservableProperty]
    public partial AidEditor? Editor { get; private set; }

    [ObservableProperty]
    public partial string? Note { get; private set; }

    public override async Task OpenAsync()
    {
        Editor = null;
        IReadOnlyList<ExamMode> modes = settings().Modes;
        Legend = [.. modes.Select(m => Chip(m, isAllowed: true))];
        IReadOnlyList<KitEntry> entries = await kit.ListAsync();
        IEnumerable<KitItem> aids = catalog().All.Select(aid =>
        {
            KitEntry? entry = entries.FirstOrDefault(e => e.Id == aid.Id);
            bool isReady = entry?.IsReady ?? (aid.Kind != AidKind.Program || desk.IsInstalled(aid.Paths));
            return new KitItem(
                aid.Id,
                aid.Name,
                isReady ? aid.Description : $"{aid.Description.Split(',')[0]}, pas encore installé",
                isReady ? PictureOf(aid) : "aide-vide",
                [.. modes.Select(m => Chip(m, m.Allows(aid.Id)))],
                entry?.Action ?? (aid.Site is null ? KitAction.None : KitAction.OpenSite),
                isReady,
                settings().CustomAids.Contains(aid));
        });
        KitEntry? office = entries.FirstOrDefault(e => !e.IsReady && catalog().Find(e.Id) is null);
        Items = office is null ? [.. aids] : [new KitItem(office.Id, office.Name, "Pas encore installé", "aide-vide", [], office.Action, isReady: false), .. aids];
        foreach (KitItem item in Items.Where(i => entries.Any(e => e.Id == i.Id && e.IsInstalling)))
        {
            _ = ActAsync(item);
        }
    }

    [RelayCommand]
    private async Task ActAsync(KitItem item)
    {
        Note = null;
        if (item.Action == KitAction.OpenSettings)
        {
            kit.OpenSettings();
            return;
        }

        if (item.Action == KitAction.OpenSite)
        {
            desk.OpenPage(catalog().Find(item.Id)!.Site!);
            return;
        }

        string? file = null;
        if (item.Action == KitAction.ChooseFile && (file = await kit.ChooseFileAsync()) is null)
        {
            return;
        }

        string description = item.Description;
        item.IsBusy = true;
        try
        {
            if (file is null)
            {
                await kit.InstallAsync(item.Id, new Progress<string>(text => item.Description = text));
            }
            else
            {
                await kit.ImportAsync(item.Id, file);
            }

            _ = desk.SendAsync(new Request { Kind = RequestKind.CheckSoon });
            await OpenAsync();
        }
        catch (Exception e) when (e is IOException or InvalidOperationException or InvalidDataException or UnauthorizedAccessException)
        {
            item.Description = description;
            item.IsBusy = false;
            Note = $"{item.Name} : {e.Message}";
        }
    }

    [RelayCommand]
    private async Task AddAsync()
    {
        Note = null;
        if (await desk.ChooseFileAsync(withExtensions: true) is { } file)
        {
            Editor = new AidEditor(file);
        }
    }

    [RelayCommand]
    private void Cancel() => Editor = null;

    [RelayCommand]
    private async Task SaveAsync()
    {
        if (Editor is not { CanSave: true } editor)
        {
            return;
        }

        bool isExtension = Path.GetExtension(editor.File).Equals(".oxt", StringComparison.OrdinalIgnoreCase);
        string id = NewId(editor.Name);
        Aid aid = new()
        {
            Id = id,
            Name = editor.Name.Trim(),
            Description = editor.Description.Trim() is { Length: > 0 } text ? text : isExtension ? "Extension de LibreOffice" : "Logiciel ajouté",
            Kind = isExtension ? AidKind.LibreOfficeExtension : AidKind.Program,
            Paths = isExtension ? [] : [AidCatalog.ToPortablePath(editor.File)],
            ExtensionNames = isExtension ? [id] : [],
        };
        Editor = null;
        try
        {
            _ = new AidCatalog([aid]);
            if (isExtension)
            {
                desk.CopyExtension(editor.File, id + ".oxt");
            }

            save(settings() with { CustomAids = [.. settings().CustomAids, aid] });
            await OpenAsync();
        }
        catch (InvalidDataException)
        {
            Note = "Seuls les logiciels installés pour tout le PC, dans Program Files, peuvent être ajoutés.";
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Note = e.Message;
        }
    }

    [RelayCommand]
    private async Task RemoveAsync(KitItem item)
    {
        PreauSettings current = settings();
        save(current with
        {
            CustomAids = [.. current.CustomAids.Where(a => a.Id != item.Id)],
            Modes = [.. current.Modes.Select(m => m with { Aids = [.. m.Aids.Where(a => a != item.Id)] })],
        });
        await OpenAsync();
    }

    private string NewId(string name)
    {
        string plain = new([.. name.ToLowerInvariant().Where(char.IsAsciiLetterOrDigit)]);
        string start = "ajout-" + (plain.Length == 0 ? "aide" : plain);
        string id = start;
        for (int n = 2; catalog().Find(id) is not null; n++)
        {
            id = $"{start}-{n}";
        }

        return id;
    }

    private static ModeChip Chip(ExamMode mode, bool isAllowed) => new(mode.Name[..1].ToUpperInvariant(), mode.Name, Colors.Of(mode.Color), isAllowed);

    private static string PictureOf(Aid aid) => "aide-" + (Drawn.Contains(aid.Id) ? aid.Id : aid.Kind == AidKind.Program ? "calculatrice" : "grammalecte");
}
