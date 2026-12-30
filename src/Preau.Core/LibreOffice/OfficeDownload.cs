using System.Globalization;
using System.Text.RegularExpressions;

namespace Preau.Core.LibreOffice;

/// <summary>Où trouver LibreOffice sur le site de la Document Foundation.</summary>
public static partial class OfficeDownload
{
    public static Uri Index { get; } = new("https://download.documentfoundation.org/libreoffice/stable/");

    /// <summary>
    /// La page liste une ou deux versions. La plus ancienne des deux a déjà reçu plusieurs corrections :
    /// c'est celle que la Document Foundation conseille quand la stabilité compte.
    /// </summary>
    public static Version ChooseVersion(string indexPage) =>
        VersionLink().Matches(indexPage).Select(m => Version.Parse(m.Groups[1].Value)).Order().FirstOrDefault()
            ?? throw new InvalidDataException("La page de LibreOffice ne donne aucune version.");

    public static Uri InstallerOf(Version version, bool isArm)
    {
        (string folder, string suffix) = isArm ? ("aarch64", "aarch64") : ("x86_64", "x86-64");
        return new Uri(Index, string.Create(CultureInfo.InvariantCulture, $"{version}/win/{folder}/LibreOffice_{version}_Win_{suffix}.msi"));
    }

    [GeneratedRegex(@"href=""(?:[^""]*/)?(\d+\.\d+\.\d+)/""")]
    private static partial Regex VersionLink();
}
