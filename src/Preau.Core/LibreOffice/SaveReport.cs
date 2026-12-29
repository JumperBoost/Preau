namespace Preau.Core.LibreOffice;

/// <summary>Ce que l'extension répond après avoir enregistré les documents.</summary>
public sealed record SaveReport(int Saved, IReadOnlyList<string> Failures)
{
    public bool Succeeded => Failures.Count == 0;

    /// <summary>Renvoie null tant que le rapport n'est pas complet.</summary>
    public static SaveReport? Parse(string text)
    {
        string[] lines = text.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (lines.Length == 0 || lines[^1] != "FIN")
        {
            return null;
        }

        return new SaveReport(
            lines.Count(l => l.StartsWith("OK ", StringComparison.Ordinal)),
            [.. lines.Where(l => l.StartsWith("ERREUR ", StringComparison.Ordinal)).Select(l => l["ERREUR ".Length..])]);
    }
}
