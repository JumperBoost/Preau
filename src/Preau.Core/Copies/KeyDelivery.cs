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
    private static readonly TimeSpan DateTolerance = TimeSpan.FromSeconds(3);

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
            Copy(files, DateTolerance);
            WorkFile[] wrong = [.. files.Where(f => !IsOnKey(f))];
            if (wrong.Length > 0)
            {
                Copy(wrong, tolerance: null);
            }

            return new DeliveryResult(wrong.All(IsOnKey) ? DeliveryProblem.None : DeliveryProblem.CopyDiffers, folder);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return new DeliveryResult(Explain(e, keyRoot), folder);
        }

        void Copy(IEnumerable<WorkFile> some, TimeSpan? tolerance) =>
            FileCopier.CopyChanged(some, destination, tolerance, f => FileHash.OpenShared(f.FullPath));

        bool IsOnKey(WorkFile file) => FileHash.Compute(file.FullPath).AsSpan()
            .SequenceEqual(FileHash.ComputeFromMedia(Path.Combine(destination, file.RelativePath)));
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
