using Preau.Core.Aids;

namespace Preau.Core.Settings;

/// <summary>Un mode de contrôle : un nom que le professeur reconnaît, et les aides disponibles.</summary>
public sealed record ExamMode
{
    public required string Id { get; init; }

    public required string Name { get; init; }

    public string Description { get; set; } = "";

    /// <summary>Couleur de l'étiquette dans le bandeau, sous la forme #RRGGBB.</summary>
    public string Color { get; set; } = "#0E7C66";

    public IReadOnlyList<string> Aids { get; set; } = [];

    public bool Allows(string aidId) => Aids.Contains(aidId, StringComparer.Ordinal);

    /// <summary>
    /// La description montrée à l'élève et au professeur. Si elle parle de la calculatrice, elle dit toujours vrai,
    /// même après un changement d'aides.
    /// </summary>
    public string Describe()
    {
        const string with = "avec calculatrice";
        const string without = "sans calculatrice";
        return Allows(AidIds.Calculator) ? Description.Replace(without, with, StringComparison.OrdinalIgnoreCase)
            : Description.Replace(with, without, StringComparison.OrdinalIgnoreCase);
    }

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
