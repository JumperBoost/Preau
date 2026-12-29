namespace Preau.Core.Updates;

/// <summary>Décrit la dernière version publiée. Le fichier est signé, l'installeur est vérifié par son empreinte.</summary>
public sealed record UpdateManifest
{
    public required string Version { get; init; }

    /// <summary>Nom du fichier dans la publication GitHub, jamais une adresse.</summary>
    public required string FileName { get; init; }

    public required long Size { get; init; }

    /// <summary>SHA-256 en hexadécimal.</summary>
    public required string Sha256 { get; init; }
}
