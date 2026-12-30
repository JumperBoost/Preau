using System.Security.Cryptography;
using System.Text.Json;

namespace Preau.Core.Updates;

/// <summary>Décrit la dernière version publiée. Le fichier est signé, l'installeur est vérifié par son empreinte.</summary>
public sealed record UpdateManifest
{
    private const long MaximumSize = 300L * 1024 * 1024;

    public required string Version { get; init; }

    /// <summary>Nom du fichier dans la publication GitHub, jamais une adresse.</summary>
    public required string FileName { get; init; }

    public required long Size { get; init; }

    /// <summary>SHA-256 en hexadécimal.</summary>
    public required string Sha256 { get; init; }

    /// <summary>La version à installer, ou null si celle en place est déjà la bonne.</summary>
    /// <param name="json">Un texte dont la signature est déjà vérifiée.</param>
    /// <param name="current">La version en place.</param>
    public static UpdateManifest? ReadIfNewer(ReadOnlySpan<byte> json, Version current)
    {
        UpdateManifest update = JsonSerializer.Deserialize(json, PreauJsonContext.Default.UpdateManifest)
            ?? throw new InvalidDataException("La description de la mise à jour est vide.");
        if (!System.Version.TryParse(update.Version, out Version? version) || version.Build < 0)
        {
            throw new InvalidDataException($"Numéro de version refusé : « {update.Version} ».");
        }

        if (update.FileName.AsSpan().ContainsAny('\\', '/', ':') || !update.FileName.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidDataException($"Nom d'installeur refusé : « {update.FileName} ».");
        }

        if (update.Size is <= 0 or > MaximumSize)
        {
            throw new InvalidDataException("Taille d'installeur refusée.");
        }

        return Normalize(version) > Normalize(current) ? update : null;
    }

    /// <summary>Ce fichier est-il exactement celui qui a été publié ?</summary>
    public bool Matches(string installer)
    {
        FileInfo file = new(installer);
        if (!file.Exists || file.Length != Size)
        {
            return false;
        }

        using FileStream stream = file.OpenRead();
        return Convert.ToHexString(SHA256.HashData(stream)).Equals(Sha256, StringComparison.OrdinalIgnoreCase);
    }

    private static Version Normalize(Version v) => new(v.Major, v.Minor, Math.Max(v.Build, 0));
}
