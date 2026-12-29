using System.Globalization;

namespace Preau.Core.Copies;

public enum DeliveryProblem
{
    None,
    NothingToDeliver,
    KeyFull,
    KeyProtected,
    KeyRemoved,
    CopyDiffers,
    Unknown,
}

public sealed record DeliveryResult(DeliveryProblem Problem, string? Folder)
{
    public bool Succeeded => Problem == DeliveryProblem.None;
}

/// <summary>Dépose la copie sur la clé du professeur. N'y lit et n'y modifie rien d'autre.</summary>
public static class KeyDelivery
{
    public static DeliveryResult Deliver(string keyRoot, string studentName, DateTimeOffset start, IReadOnlyList<WorkFile> files)
    {
        if (files.Count == 0)
        {
            return new DeliveryResult(DeliveryProblem.NothingToDeliver, null);
        }

        string date = start.ToString("yyyy-MM-dd HH'h'mm", CultureInfo.InvariantCulture);
        string folder = $"{SafeName.From(studentName, "Copie")} - {date}";
        string destination = Path.Combine(keyRoot, folder);
        try
        {
            FileCopier.CopyChanged(files, destination);
            foreach (WorkFile file in files)
            {
                byte[] expected = FileHash.Compute(file.FullPath);
                byte[] actual = FileHash.ComputeFromMedia(Path.Combine(destination, file.RelativePath));
                if (!expected.AsSpan().SequenceEqual(actual))
                {
                    return new DeliveryResult(DeliveryProblem.CopyDiffers, folder);
                }
            }

            return new DeliveryResult(DeliveryProblem.None, folder);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return new DeliveryResult(Explain(e, keyRoot), folder);
        }
    }

    internal static DeliveryProblem Explain(Exception error, string keyRoot)
    {
        if (!Directory.Exists(keyRoot))
        {
            return DeliveryProblem.KeyRemoved;
        }

        // Codes d'erreur Windows, dans les 16 bits de poids faible.
        return (error.HResult & 0xFFFF) switch
        {
            39 or 112 => DeliveryProblem.KeyFull,
            5 or 19 => DeliveryProblem.KeyProtected,
            2 or 3 or 21 or 31 or 55 or 433 or 1006 or 1117 or 1167 => DeliveryProblem.KeyRemoved,
            _ => error is UnauthorizedAccessException ? DeliveryProblem.KeyProtected : DeliveryProblem.Unknown,
        };
    }
}
