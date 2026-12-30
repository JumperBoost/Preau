using System.Globalization;
using System.Text.RegularExpressions;

namespace Preau.Core.LibreOffice;

/// <summary>Où trouver LibreOffice sur le site de la Document Foundation.</summary>
public static partial class OfficeDownload
{
    public static Uri Index { get; } = new("https://download.documentfoundation.org/libreoffice/stable/");

    /// <summary>
    /// La page garde plusieurs générations, dont des anciennes qui ne sont plus corrigées. La bonne est
    /// la plus récente qui a déjà reçu quelques corrections : jamais une génération qui vient de sortir.
    /// </summary>
    public static Version ChooseVersion(string indexPage)
    {
        const int settled = 3;
        Version[] versions = [.. VersionLink().Matches(indexPage).Select(m => Version.Parse(m.Groups[1].Value)).OrderDescending()];
        return versions.FirstOrDefault(v => v.Build >= settled) ?? versions.FirstOrDefault()
            ?? throw new InvalidDataException("La page de LibreOffice ne donne aucune version.");
    }

    public static Uri InstallerOf(Version version, bool isArm)
    {
        (string folder, string suffix) = isArm ? ("aarch64", "aarch64") : ("x86_64", "x86-64");
        return new Uri(Index, string.Create(CultureInfo.InvariantCulture, $"{version}/win/{folder}/LibreOffice_{version}_Win_{suffix}.msi"));
    }

    [GeneratedRegex(@"href=""(?:[^""]*/)?(\d+\.\d+\.\d+)/""")]
    private static partial Regex VersionLink();
}
