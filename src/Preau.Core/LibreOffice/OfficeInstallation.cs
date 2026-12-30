namespace Preau.Core.LibreOffice;

/// <summary>Le LibreOffice installé sur ce PC.</summary>
public sealed record OfficeInstallation(string ProgramFolder)
{
    public string Soffice => Path.Combine(ProgramFolder, OperatingSystem.IsWindows() ? "soffice.exe" : "soffice");

    public string Unopkg => Path.Combine(ProgramFolder, OperatingSystem.IsWindows() ? "unopkg.com" : "unopkg");

    public string ShareFolder => Path.Combine(Path.GetDirectoryName(ProgramFolder)!, "share");

    public static OfficeInstallation? Find()
    {
        foreach (Environment.SpecialFolder root in new[] { Environment.SpecialFolder.ProgramFiles, Environment.SpecialFolder.ProgramFilesX86 })
        {
            OfficeInstallation office = new(Path.Combine(Environment.GetFolderPath(root), "LibreOffice", "program"));
            if (File.Exists(office.Soffice))
            {
                return office;
            }
        }

        return null;
    }
}
