using System.IO.Compression;
using System.Xml.Linq;

namespace Preau.Core.LibreOffice;

/// <summary>
/// La petite extension LibreOffice de Préau. Elle enregistre les documents ouverts et crée leur PDF
/// quand l'élève clique sur Terminer, sans simuler de touches du clavier. Elle peut aussi lire à voix haute.
/// </summary>
public static class PreauExtension
{
    public const string FileName = "Preau.oxt";

    private const string ResourcePrefix = "oxt/";
    private const string Manifest = "META-INF/manifest.xml";

    private static readonly string[] ReadAloudFiles = ["Addons.xcu", "WriterWindowState.xcu"];

    /// <param name="readAloud">Ajoute les boutons « Lire » et « Arrêter la lecture ».</param>
    public static byte[] Build(bool readAloud)
    {
        using MemoryStream file = new();
        using (ZipArchive archive = new(file, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach (string resource in Resources())
            {
                Add(archive, resource, readAloud);
            }
        }

        return file.ToArray();
    }

    private static void Add(ZipArchive archive, string resource, bool readAloud)
    {
        string name = resource[ResourcePrefix.Length..];
        if (!readAloud && ReadAloudFiles.Contains(name))
        {
            return;
        }

        // Une date fixe : la même extension donne toujours le même fichier, donc le même profil.
        ZipArchiveEntry entry = archive.CreateEntry(name);
        entry.LastWriteTime = new DateTimeOffset(2027, 1, 1, 0, 0, 0, TimeSpan.Zero);
        using Stream source = typeof(PreauExtension).Assembly.GetManifestResourceStream(resource)!;
        using Stream target = entry.Open();
        if (!readAloud && name == Manifest)
        {
            XDocument manifest = XDocument.Load(source);
            manifest.Root!.Elements().Where(e => e.Attributes().Any(a => ReadAloudFiles.Contains(a.Value))).Remove();
            manifest.Save(target);
        }
        else
        {
            source.CopyTo(target);
        }
    }

    /// <summary>
    /// Argument à passer à soffice.exe. LibreOffice, déjà ouvert, enregistre tout, crée les PDF, puis écrit
    /// <c>token.txt</c> dans <paramref name="outputFolder"/>.
    /// </summary>
    public static string SaveAllArgument(string workFolder, string outputFolder, string token) =>
        Call("SaveAll", workFolder, outputFolder, token);

    /// <summary>Comme <see cref="SaveAllArgument"/>, sans PDF et seulement pour ce qui a changé.</summary>
    public static string SaveChangedArgument(string workFolder, string outputFolder, string token) =>
        Call("SaveChanged", workFolder, outputFolder, token);

    private static string Call(string macro, string workFolder, string outputFolder, string token)
    {
        if (workFolder.Contains('"') || outputFolder.Contains('"') || token.Any(c => !char.IsAsciiLetterOrDigit(c)))
        {
            throw new ArgumentException("Chemin ou jeton refusé.");
        }

        string work = ProfileSettings.ToFileUrl(workFolder);
        string output = ProfileSettings.ToFileUrl(outputFolder);
        return $"macro:///Preau.Copies.{macro}(\"{work}\",\"{output}\",\"{token}\")";
    }

    private static IEnumerable<string> Resources() =>
        typeof(PreauExtension).Assembly.GetManifestResourceNames().Where(n => n.StartsWith(ResourcePrefix, StringComparison.Ordinal));
}
