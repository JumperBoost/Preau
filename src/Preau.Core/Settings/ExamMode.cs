using Preau.Core.Aids;

namespace Preau.Core.Settings;

/// <summary>Un mode de contrôle : un nom que le professeur reconnaît, et les aides disponibles.</summary>
public sealed record ExamMode
{
    public required string Id { get; init; }

    public required string Name { get; init; }

    public string Description { get; init; } = "";

    /// <summary>Couleur de l'étiquette dans le bandeau, sous la forme #RRGGBB.</summary>
    public string Color { get; init; } = "#1F6F63";

    public IReadOnlyList<string> Aids { get; init; } = [];

    public bool Allows(string aidId) => Aids.Contains(aidId, StringComparer.Ordinal);

    /// <summary>Aides capables de corriger l'orthographe alors que le correcteur de ce mode est coupé.</summary>
    public IReadOnlyList<Aid> FindSpellingLeaks(AidCatalog catalog)
    {
        if (Allows(AidIds.SpellChecker))
        {
            return [];
        }

        return [.. Aids.Select(catalog.Find).OfType<Aid>().Where(a => a.CanCorrectSpelling)];
    }
}
