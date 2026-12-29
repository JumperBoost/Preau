using System.Security.Cryptography;
using System.Text.Json;

namespace Preau.Core.Updates;

/// <summary>N'accepte que des mises à jour signées, plus récentes et intactes.</summary>
public sealed class UpdateVerifier(IReadOnlyList<string> trustedPublicKeys)
{
    private const long MaxInstallerSize = 300L * 1024 * 1024;

    /// <summary>
    /// Renvoie la mise à jour à installer, ou null si la version en place est déjà la bonne.
    /// Lève <see cref="CryptographicException"/> si la signature ne vient pas de Préau.
    /// </summary>
    public UpdateManifest? Check(ReadOnlySpan<byte> manifest, ReadOnlySpan<byte> signature, Version current)
    {
        if (!IsSigned(manifest, signature))
        {
            throw new CryptographicException("La mise à jour n'est pas signée par Préau.");
        }

        UpdateManifest update = JsonSerializer.Deserialize(manifest, PreauJsonContext.Default.UpdateManifest)
            ?? throw new InvalidDataException("La description de la mise à jour est vide.");
        if (!Version.TryParse(update.Version, out Version? version) || version.Build < 0)
        {
            throw new InvalidDataException($"Numéro de version refusé : « {update.Version} ».");
        }

        if (update.FileName != Path.GetFileName(update.FileName)
            || update.FileName.AsSpan().ContainsAny('\\', '/', ':')
            || !update.FileName.EndsWith(".msi", StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidDataException($"Nom d'installeur refusé : « {update.FileName} ».");
        }

        if (update.Size is <= 0 or > MaxInstallerSize)
        {
            throw new InvalidDataException("Taille d'installeur refusée.");
        }

        return Normalize(version) > Normalize(current) ? update : null;
    }

    public static bool IsIntact(string installer, UpdateManifest update)
    {
        FileInfo file = new(installer);
        if (!file.Exists || file.Length != update.Size)
        {
            return false;
        }

        using FileStream stream = file.OpenRead();
        return Convert.ToHexString(SHA256.HashData(stream)).Equals(update.Sha256, StringComparison.OrdinalIgnoreCase);
    }

    private bool IsSigned(ReadOnlySpan<byte> manifest, ReadOnlySpan<byte> signature)
    {
        foreach (string publicKey in trustedPublicKeys)
        {
            using ECDsa key = ECDsa.Create();
            key.ImportFromPem(publicKey);
            if (key.VerifyData(manifest, signature, HashAlgorithmName.SHA256, DSASignatureFormat.Rfc3279DerSequence))
            {
                return true;
            }
        }

        return false;
    }

    private static Version Normalize(Version v) => new(v.Major, v.Minor, Math.Max(v.Build, 0));
}
