using System.Text.Json;

namespace Preau.Core.Aids;

/// <summary>Les aides connues : celles livrées avec Préau, complétées par les fichiers de l'administrateur.</summary>
public sealed class AidCatalog
{
    private static readonly string[] ProgramRoots = ["%ProgramFiles%/", "%ProgramFiles(x86)%/"];
    private static readonly string[] AllowedRoots = [.. ProgramRoots, "%windir%/"];

    /// <summary>Des dossiers de Program Files partagés par tout le PC : les permettre ouvrirait trop de portes.</summary>
    private static readonly string[] SharedFolders = ["Common Files", "WindowsApps", "ModifiableWindowsApps", "Windows NT", "Preau"];

    private readonly Dictionary<string, Aid> _aids;

    public AidCatalog(IEnumerable<Aid> aids)
    {
        _aids = new Dictionary<string, Aid>(StringComparer.Ordinal);
        foreach (Aid aid in aids)
        {
            Validate(aid);
            if (!_aids.TryAdd(aid.Id, aid))
            {
                throw new InvalidDataException($"L'aide « {aid.Id} » est décrite deux fois.");
            }
        }
    }

    public IReadOnlyCollection<Aid> All => _aids.Values;

    public Aid? Find(string id) => _aids.GetValueOrDefault(id);

    /// <summary>Les aides ajoutées par l'administrateur, que Préau ne connaît pas d'avance.</summary>
    public IReadOnlyCollection<Aid> Added { get; private init; } = [];

    public AidCatalog With(IReadOnlyList<Aid> added) => new(_aids.Values.Concat(added)) { Added = added };

    public static AidCatalog LoadBuiltin()
    {
        using Stream stream = typeof(AidCatalog).Assembly.GetManifestResourceStream("aids/catalog.json")
            ?? throw new InvalidOperationException("Le catalogue des aides manque dans le programme.");
        return new AidCatalog(Read(stream));
    }

    public static IReadOnlyList<Aid> Read(Stream json) =>
        JsonSerializer.Deserialize(json, PreauJsonContext.Default.IReadOnlyListAid)
            ?? throw new InvalidDataException("Le catalogue des aides est vide.");

    /// <summary>
    /// Un élève peut écrire hors de Program Files et de Windows. Accepter un logiciel ailleurs
    /// lui permettrait de le remplacer par un autre.
    /// </summary>
    public static bool IsProtectedPath(string path)
    {
        string normalized = path.Replace('\\', '/');
        return AllowedRoots.Any(root => normalized.StartsWith(root, StringComparison.OrdinalIgnoreCase))
            && !normalized.Split('/').Contains("..")
            && normalized.EndsWith(".exe", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>« %ProgramFiles%/X/* » : tout le dossier d'un logiciel fait de plusieurs programmes. Jamais Program Files en entier.</summary>
    public static bool IsProtectedFolder(string path)
    {
        string normalized = path.Replace('\\', '/');
        return normalized.EndsWith("/*", StringComparison.Ordinal)
            && IsProtectedPath(normalized[..^1] + "x.exe")
            && ProgramRoots.FirstOrDefault(r => normalized.StartsWith(r, StringComparison.OrdinalIgnoreCase)) is { } root
            && normalized[root.Length..].Split('/')[0] is { Length: > 1 } folder
            && !SharedFolders.Contains(folder, StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>« C:\Program Files\X\y.exe » devient « %ProgramFiles%/X/y.exe », valable sur un autre PC.</summary>
    public static string ToPortablePath(string path)
    {
        (string Name, Environment.SpecialFolder Folder)[] roots =
        [
            ("%ProgramFiles(x86)%", Environment.SpecialFolder.ProgramFilesX86),
            ("%ProgramFiles%", Environment.SpecialFolder.ProgramFiles),
            ("%windir%", Environment.SpecialFolder.Windows),
        ];
        foreach ((string name, Environment.SpecialFolder special) in roots)
        {
            string folder = Environment.GetFolderPath(special);
            if (folder.Length > 0 && path.StartsWith(folder + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
            {
                return name + path[folder.Length..].Replace('\\', '/');
            }
        }

        return path.Replace('\\', '/');
    }

    private static void Validate(Aid aid)
    {
        if (string.IsNullOrWhiteSpace(aid.Id) || aid.Id.Any(c => !char.IsAsciiLetterLower(c) && !char.IsAsciiDigit(c) && c != '-'))
        {
            throw new InvalidDataException($"Identifiant d'aide refusé : « {aid.Id} ».");
        }

        if (aid.Kind == AidKind.Program && (aid.Paths.Count == 0 || !aid.Paths.All(p => IsProtectedPath(p) || IsProtectedFolder(p))))
        {
            throw new InvalidDataException($"L'aide « {aid.Id} » doit être un logiciel de Program Files ou de Windows.");
        }

        if (aid.Kind == AidKind.LibreOfficeExtension && aid.ExtensionNames.Count == 0)
        {
            throw new InvalidDataException($"L'aide « {aid.Id} » ne dit pas quel fichier .oxt chercher.");
        }
    }
}
