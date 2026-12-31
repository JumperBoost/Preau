using System.Text.RegularExpressions;

namespace Preau.Core.Checks;

/// <summary>Enlève d'un texte à envoyer ce qui dirait de qui il vient.</summary>
public static partial class Privacy
{
    private const string Hidden = "(caché)";

    /// <param name="names">Nom de l'élève, du PC et des comptes.</param>
    public static string Hide(string text, IEnumerable<string> names)
    {
        text = UserFolder().Replace(text, $"$1{Hidden}");
        foreach (string name in names.Select(n => n.Trim()).Where(n => n.Length > 1).Distinct(StringComparer.OrdinalIgnoreCase).OrderByDescending(n => n.Length))
        {
            text = Regex.Replace(text, $@"(?<!\w){Regex.Escape(name)}(?!\w)", Hidden, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        }

        return text;
    }

    [GeneratedRegex(@"([A-Z]:\\+(?:Users|Utilisateurs)\\+)[^\\/:*?""<>|\r\n]+", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex UserFolder();
}
