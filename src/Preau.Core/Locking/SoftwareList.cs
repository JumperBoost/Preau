using System.Text.Json;

namespace Preau.Core.Locking;

/// <summary>Un logiciel que l'élève peut ouvrir dans tous les modes.</summary>
public sealed record AllowedSoftware
{
    public required string Name { get; init; }

    /// <summary>
    /// Fichiers à essayer, avec %ProgramFiles%, %ProgramFiles(x86)% ou %windir%. Le premier trouvé compte.
    /// « dossier/* » permet tout un dossier, pour un logiciel fait de plusieurs programmes.
    /// </summary>
    public required IReadOnlyList<string> Paths { get; init; }

    /// <summary>Le contrôle est impossible sans lui.</summary>
    public bool Required { get; init; }
}

/// <summary>
/// Ce qui s'ouvre et ce qui est bloqué pendant un contrôle. Cette liste est séparée du programme :
/// une version signée plus récente peut la remplacer quand Windows change.
/// </summary>
public sealed record SoftwareList
{
    public required int Version { get; init; }

    public required IReadOnlyList<AllowedSoftware> Allowed { get; init; }

    /// <summary>Outils de Windows interdits à l'élève, écrits comme dans AppLocker.</summary>
    public required IReadOnlyList<string> BlockedPaths { get; init; }

    /// <summary>Éditeurs d'applications du Store acceptés : Windows lui-même, pour le menu Démarrer et la recherche.</summary>
    public required IReadOnlyList<string> AllowedPublishers { get; init; }

    /// <summary>Applications de Windows interdites malgré leur éditeur, par exemple les widgets.</summary>
    public IReadOnlyList<string> BlockedPackages { get; set; } = [];

    /// <summary>
    /// Programmes de Windows qui peuvent montrer une fenêtre pendant un contrôle. Préau ferme les autres : la liste
    /// des outils interdits ne peut pas connaître ceux que Windows ajoutera. Vide, rien n'est fermé pour cette raison.
    /// </summary>
    public IReadOnlyList<string> WindowsScreens { get; set; } = [];

    /// <summary>
    /// Programmes que Windows ouvre pour lui-même, comme celui de la recherche. L'élève ne peut pas les lancer,
    /// mais Préau ne les ferme pas : Windows les rouvrirait sans fin.
    /// </summary>
    public IReadOnlyList<string> OpenedByWindows { get; set; } = [];

    /// <summary>
    /// Composants de Windows avec lesquels d'autres logiciels dessinent leur fenêtre, comme WebView2 pour PDF24.
    /// Permis seulement dans un mode qui a un logiciel ajouté : sans eux, il ne s'ouvrirait pas.
    /// </summary>
    public IReadOnlyList<string> UsedByAddedSoftware { get; set; } = [];

    /// <summary>
    /// Outils interdits que Windows lance un instant à chaque ouverture, comme l'envoi par Bluetooth. Le filtre
    /// les laisse passer, sinon Windows peut afficher un refus. Préau ferme ceux qui restent ouverts.
    /// </summary>
    public IReadOnlyList<string> ClosedByPreau { get; set; } = [];

    public static SoftwareList LoadBuiltin()
    {
        using Stream stream = typeof(SoftwareList).Assembly.GetManifestResourceStream("locking/software.json")
            ?? throw new InvalidOperationException("La liste des logiciels manque dans le programme.");
        return Read(stream);
    }

    /// <summary>La liste reçue par mise à jour si elle est plus récente, sinon celle du programme.</summary>
    public static SoftwareList Load(string receivedPath)
    {
        SoftwareList builtin = LoadBuiltin();
        try
        {
            using FileStream stream = File.OpenRead(receivedPath);
            SoftwareList received = Read(stream);
            return received.Version > builtin.Version ? received : builtin;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidDataException or JsonException)
        {
            return builtin;
        }
    }

    public static SoftwareList Read(Stream json)
    {
        SoftwareList list = JsonSerializer.Deserialize(json, PreauJsonContext.Default.SoftwareList)
            ?? throw new InvalidDataException("La liste des logiciels est vide.");
        string? refused = list.Allowed.SelectMany(a => a.Paths)
            .Concat(list.WindowsScreens)
            .Concat(list.OpenedByWindows)
            .Concat(list.UsedByAddedSoftware)
            .Concat(list.ClosedByPreau)
            .FirstOrDefault(p => !IsProtected(p));
        if (refused is not null)
        {
            throw new InvalidDataException($"Emplacement refusé dans la liste des logiciels : « {refused} ».");
        }

        return list;
    }

    private static bool IsProtected(string path) =>
        Aids.AidCatalog.IsProtectedPath(path)
        || path.EndsWith("/*", StringComparison.Ordinal) && path.Count(c => c == '/') >= 2 && Aids.AidCatalog.IsProtectedPath(path[..^1] + "x.exe");
}
