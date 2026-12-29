using System.Text.Json;

namespace Preau.Core.Aids;

/// <summary>Les aides connues : celles livrées avec Préau, complétées par les fichiers de l'administrateur.</summary>
public sealed class AidCatalog
{
    private static readonly string[] AllowedRoots = ["%ProgramFiles%/", "%ProgramFiles(x86)%/", "%windir%/"];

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

    public AidCatalog With(IEnumerable<Aid> others) => new(_aids.Values.Concat(others));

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

    private static void Validate(Aid aid)
    {
        if (string.IsNullOrWhiteSpace(aid.Id) || aid.Id.Any(c => !char.IsAsciiLetterLower(c) && !char.IsAsciiDigit(c) && c != '-'))
        {
            throw new InvalidDataException($"Identifiant d'aide refusé : « {aid.Id} ».");
        }

        if (aid.Kind == AidKind.Program && (aid.Paths.Count == 0 || !aid.Paths.All(IsProtectedPath)))
        {
            throw new InvalidDataException($"L'aide « {aid.Id} » doit être un logiciel de Program Files ou de Windows.");
        }

        if (aid.Kind == AidKind.LibreOfficeExtension && aid.ExtensionNames.Count == 0)
        {
            throw new InvalidDataException($"L'aide « {aid.Id} » ne dit pas quel fichier .oxt chercher.");
        }
    }
}
