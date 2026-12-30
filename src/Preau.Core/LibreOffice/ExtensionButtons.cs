using System.IO.Compression;
using System.Xml.Linq;

namespace Preau.Core.LibreOffice;

/// <summary>Les boutons qu'une extension ajoute à LibreOffice.</summary>
public static class ExtensionButtons
{
    private static readonly XNamespace Oor = "http://openoffice.org/2001/registry";

    /// <returns>Où LibreOffice range les réglages de ces boutons, par exemple « /org.openoffice.Office.Addons/…/cmb04 ».</returns>
    public static IReadOnlyList<string> Find(string extension, IReadOnlyList<string> commands)
    {
        if (commands.Count == 0)
        {
            return [];
        }

        List<string> buttons = [];
        using ZipArchive archive = ZipFile.OpenRead(extension);
        foreach (ZipArchiveEntry entry in archive.Entries.Where(e => e.Name.EndsWith(".xcu", StringComparison.OrdinalIgnoreCase)))
        {
            using Stream stream = entry.Open();
            XElement root = XDocument.Load(stream).Root!;
            if (Name(root) == "Addons")
            {
                buttons.AddRange(root.Descendants("node").Where(n => Opens(n, commands)).Select(FindPath));
            }
        }

        return [.. buttons.Distinct(StringComparer.Ordinal)];
    }

    private static bool Opens(XElement node, IReadOnlyList<string> commands) =>
        node.Elements("prop").FirstOrDefault(p => Name(p) == "URL") is { } address
        && commands.Any(c => address.Value.Trim().StartsWith(c, StringComparison.OrdinalIgnoreCase));

    private static string FindPath(XElement node) =>
        "/org.openoffice.Office.Addons/" + string.Join('/', node.AncestorsAndSelf("node").Reverse().Select(Name));

    private static string? Name(XElement element) => (string?)element.Attribute(Oor + "name");
}
