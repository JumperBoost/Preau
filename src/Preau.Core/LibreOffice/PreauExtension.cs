using System.IO.Compression;

namespace Preau.Core.LibreOffice;

/// <summary>
/// La petite extension LibreOffice de Préau. Elle enregistre les documents ouverts et crée leur PDF
/// quand l'élève clique sur Terminer, sans simuler de touches du clavier.
/// </summary>
public static class PreauExtension
{
    public const string FileName = "Preau.oxt";

    private const string ResourcePrefix = "oxt/";

    public static void Write(Stream output)
    {
        using ZipArchive archive = new(output, ZipArchiveMode.Create, leaveOpen: true);
        foreach (string resource in Resources())
        {
            using Stream source = typeof(PreauExtension).Assembly.GetManifestResourceStream(resource)!;
            using Stream target = archive.CreateEntry(resource[ResourcePrefix.Length..]).Open();
            source.CopyTo(target);
        }
    }

    /// <summary>
    /// Argument à passer à soffice.exe. LibreOffice, déjà ouvert, enregistre tout puis écrit
    /// <c>token.txt</c> dans <paramref name="outputFolder"/>.
    /// </summary>
    public static string SaveAllArgument(string workFolder, string outputFolder, string token)
    {
        if (workFolder.Contains('"') || outputFolder.Contains('"') || token.Any(c => !char.IsAsciiLetterOrDigit(c)))
        {
            throw new ArgumentException("Chemin ou jeton refusé.");
        }

        string work = ProfileSettings.ToFileUrl(workFolder);
        string output = ProfileSettings.ToFileUrl(outputFolder);
        return $"macro:///Preau.Copies.SaveAll(\"{work}\",\"{output}\",\"{token}\")";
    }

    private static IEnumerable<string> Resources() =>
        typeof(PreauExtension).Assembly.GetManifestResourceNames().Where(n => n.StartsWith(ResourcePrefix, StringComparison.Ordinal));
}
