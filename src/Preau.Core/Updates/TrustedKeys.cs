using System.Security.Cryptography;

namespace Preau.Core.Updates;

/// <summary>
/// Les clés publiques de Préau. La clé privée n'est que dans les secrets de GitHub. Pour en changer,
/// publier d'abord une version qui connaît l'ancienne et la nouvelle.
/// </summary>
public static class TrustedKeys
{
    public static IReadOnlyList<string> Current { get; } =
    [
        """
        -----BEGIN PUBLIC KEY-----
        MFkwEwYHKoZIzj0CAQYIKoZIzj0DAQcDQgAEQoVTh2qYmcCF2Z1a5mX+lVULkeqP
        iyQjOAUyA5SCCb3NanvzzSgPWzN/8EYroo1K10tNQvuJyygTZqKn0Ex6DQ==
        -----END PUBLIC KEY-----
        """,
    ];

    public static bool IsSigned(IReadOnlyList<string> publicKeys, ReadOnlySpan<byte> data, ReadOnlySpan<byte> signature)
    {
        foreach (string publicKey in publicKeys)
        {
            using ECDsa key = ECDsa.Create();
            key.ImportFromPem(publicKey);
            if (key.VerifyData(data, signature, HashAlgorithmName.SHA256, DSASignatureFormat.Rfc3279DerSequence))
            {
                return true;
            }
        }

        return false;
    }
}
