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
/// <param name="path">Un programme, une extension de LibreOffice, ou le dossier d'un logiciel.</param>
/// <param name="programs">Ce que contient le dossier. Null pour un seul fichier.</param>
internal sealed partial class AidEditor(string path, IReadOnlyList<string>? programs = null) : ObservableObject
{
    public string File { get; } = path;

    public bool IsFolder => programs is not null;

    public bool IsExtension => Path.GetExtension(File).Equals(".oxt", StringComparison.OrdinalIgnoreCase);

    public string FileName => Path.GetFileName(File);

    /// <summary>Tout ce que l'élève pourra ouvrir : l'administrateur le lit avant d'accepter.</summary>
    public string? Programs { get; } = programs is null ? null
        : $"{(programs.Count == 1 ? "1 programme sera permis" : $"{programs.Count} programmes seront permis")} : {string.Join(", ", programs)}";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanSave))]
    public partial string Name { get; set; } = programs is null ? Path.GetFileNameWithoutExtension(path) : Path.GetFileName(path);

    [ObservableProperty]
    public partial string Description { get; set; } = "";

    public bool CanSave => !string.IsNullOrWhiteSpace(Name);
}

internal sealed partial class KitPage(IDesk desk, IKit kit, Func<PreauSettings> settings, Action<PreauSettings> save, Func<AidCatalog> catalog)
    : DeskPage("La trousse", "Toutes les aides, et les modes qui les utilisent.")
{
    private static readonly HashSet<string> Drawn =
        ["correcteur", "grammalecte", "pdf", "lecture-vocale", "loupe", "cartable-fantastique", "calculatrice", "geogebra"];

    public override string? Help => "trousse";

    [ObservableProperty]
    public partial IReadOnlyList<ModeChip> Legend { get; private set; } = [];

    [ObservableProperty]
    public partial IReadOnlyList<KitItem> Items { get; private set; } = [];

    /// <summary>« Que faut-il ajouter ? » : un fichier, ou le dossier d'un logiciel.</summary>
    [ObservableProperty]
    public partial bool IsChoosing { get; private set; }

    [ObservableProperty]
    public partial AidEditor? Editor { get; private set; }

    [ObservableProperty]
    public partial string? Note { get; private set; }

    public override async Task OpenAsync()
    {
        (Editor, IsChoosing) = (null, false);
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
            await desk.OpenPageAsync(catalog().Find(item.Id)!.Site!);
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
    private void Add() => (Note, Editor, IsChoosing) = (null, null, true);

    [RelayCommand]
    private async Task AddFileAsync()
    {
        if (await desk.ChooseFileAsync() is not { } file)
        {
            return;
        }

        IsChoosing = false;
        AidEditor editor = new(file);
        if (!editor.IsExtension && await FindWritableAsync(file) is not null)
        {
            Note = "L'élève peut remplacer ce programme par un autre. " + (AidCatalog.IsProtectedPath(AidCatalog.ToPortablePath(file))
                ? "Choisir un autre logiciel."
                : "Réinstaller ce logiciel dans Program Files, pour tout le PC.");
            return;
        }

        Editor = editor;
    }

    /// <summary>Pour un logiciel fait de plusieurs programmes. Refusé avant même de demander un nom.</summary>
    [RelayCommand]
    private async Task AddFolderAsync()
    {
        if (await desk.ChooseFolderAsync() is not { } folder)
        {
            return;
        }

        IsChoosing = false;
        if (!AidCatalog.IsProtectedFolder(ToPattern(folder)))
        {
            Note = "Choisir le dossier d'un seul logiciel, dans Program Files.";
            return;
        }

        IReadOnlyList<string> programs = await Task.Run(() => desk.ListPrograms(folder));
        if (programs.Count == 0)
        {
            Note = $"Il n'y a aucun programme dans {Path.GetFileName(folder)}.";
            return;
        }

        if (await FindWritableAsync(folder) is { } open)
        {
            // Si seul un dossier du logiciel est ouvert, ses programmes peuvent être sûrs, un par un.
            Note = $"L'élève peut écrire dans « {Path.GetFileName(open)} » et y mettre un autre programme. "
                + (open == folder ? "Choisir un autre logiciel." : "Ajouter seulement le programme utile.");
            return;
        }

        Editor = new AidEditor(folder, programs);
    }

    /// <summary>Lire les droits d'un gros logiciel prend un moment. Un droit illisible ne vaut pas un droit fermé.</summary>
    private Task<string?> FindWritableAsync(string path) => Task.Run(() =>
    {
        try
        {
            return desk.FindWritable(path);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return path;
        }
    });

    [RelayCommand]
    private void Cancel() => (Editor, IsChoosing) = (null, false);

    [RelayCommand]
    private async Task SaveAsync()
    {
        if (Editor is not { CanSave: true } editor)
        {
            return;
        }

        bool isExtension = editor.IsExtension;
        string id = NewId(editor.Name);
        Aid aid = new()
        {
            Id = id,
            Name = editor.Name.Trim(),
            Description = editor.Description.Trim() is { Length: > 0 } text ? text : isExtension ? "Extension de LibreOffice" : "Logiciel ajouté",
            Kind = isExtension ? AidKind.LibreOfficeExtension : AidKind.Program,
            Paths = isExtension ? [] : [editor.IsFolder ? ToPattern(editor.File) : AidCatalog.ToPortablePath(editor.File)],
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

    private static string ToPattern(string folder) => AidCatalog.ToPortablePath(Path.TrimEndingDirectorySeparator(folder)) + "/*";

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
