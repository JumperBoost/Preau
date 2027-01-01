namespace Preau.Core.Aids;

public enum AidKind
{
    /// <summary>Réglage de LibreOffice, sans rien à installer.</summary>
    Builtin,

    /// <summary>Extension .oxt fournie par l'administrateur.</summary>
    LibreOfficeExtension,

    /// <summary>Logiciel installé pour tous les comptes.</summary>
    Program,
}

/// <summary>Une aide que l'administrateur peut activer dans un mode. Décrite par des données, jamais par du code.</summary>
public sealed record Aid
{
    public required string Id { get; init; }

    public required string Name { get; init; }

    public required string Description { get; init; }

    public required AidKind Kind { get; init; }

    /// <summary>
    /// Emplacements possibles du logiciel, avec %ProgramFiles%, %ProgramFiles(x86)% ou %windir%. « dossier/* » : tout un dossier.
    /// « GeoGebra 5*/… » : un dossier qui porte sa version. Le premier trouvé est celui que l'élève ouvre.
    /// </summary>
    public IReadOnlyList<string> Paths { get; set; } = [];

    /// <summary>Applications du Store ouvertes par ce logiciel, sous leur nom de paquet.</summary>
    public IReadOnlyList<string> Packages { get; set; } = [];

    /// <summary>Début du nom des fichiers .oxt reconnus.</summary>
    public IReadOnlyList<string> ExtensionNames { get; set; } = [];

    /// <summary>
    /// Début des commandes de l'extension qui ouvrent une calculatrice. Leurs boutons disparaissent
    /// dans un mode sans calculatrice.
    /// </summary>
    public IReadOnlyList<string> CalculatorCommands { get; set; } = [];

    /// <summary>D'où Préau peut télécharger l'extension. Absent : l'administrateur fournit le fichier.</summary>
    public AidDownload? Download { get; init; }

    /// <summary>La page où l'administrateur trouve un logiciel que Préau n'installe pas lui-même.</summary>
    public Uri? Site { get; init; }

    /// <summary>L'aide peut corriger l'orthographe : la gestion prévient si le correcteur du mode est coupé.</summary>
    public bool CanCorrectSpelling { get; init; }
}

/// <param name="Sha256">Empreinte du fichier attendu : un autre fichier est refusé.</param>
public sealed record AidDownload(Uri Address, string Sha256);
