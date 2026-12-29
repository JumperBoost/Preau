using System.Xml;
using System.Xml.Linq;

namespace Preau.Core.LibreOffice;

/// <summary>
/// Langues que le LibreOffice installé sait corriger. Une liste écrite à l'avance ne suffit pas :
/// il resterait un correcteur en choisissant, par exemple, « Français (Sénégal) ».
/// </summary>
public static class InstalledDictionaries
{
    private static readonly XNamespace Oor = "http://openoffice.org/2001/registry";

    /// <param name="shareFolder">Dossier « share » de LibreOffice, où sont aussi les extensions communes.</param>
    public static IReadOnlyList<string> FindSpellingLocales(string shareFolder)
    {
        SortedSet<string> locales = new(StringComparer.Ordinal);
        EnumerationOptions options = new() { RecurseSubdirectories = true, MatchCasing = MatchCasing.CaseInsensitive };
        foreach (string file in Directory.EnumerateFiles(shareFolder, "dictionaries.xcu", options))
        {
            locales.UnionWith(Read(file));
        }

        return [.. locales];
    }

    private static IEnumerable<string> Read(string file)
    {
        XDocument document;
        try
        {
            document = XDocument.Load(file);
        }
        catch (XmlException e)
        {
            throw new InvalidDataException($"Dictionnaire illisible : {file}", e);
        }

        return document.Descendants("node")
            .Where(node => Value(node, "Format") == "DICT_SPELL")
            .SelectMany(node => (Value(node, "Locales") ?? "").Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
    }

    private static string? Value(XElement node, string property) =>
        node.Elements("prop").FirstOrDefault(p => (string?)p.Attribute(Oor + "name") == property)?.Element("value")?.Value.Trim();
}
