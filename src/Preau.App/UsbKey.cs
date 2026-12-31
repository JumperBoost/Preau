using Preau.Windows.Storage;

namespace Preau.App;

/// <summary>Une clé ou un disque USB branché.</summary>
/// <param name="Name">« PROF (E:) », ce que l'Explorateur affiche aussi.</param>
internal sealed record UsbKey(string Root, string Name)
{
    /// <summary>« Copier sur PROF (E:) », pour choisir entre plusieurs.</summary>
    public string Action => $"Copier sur {Name}";

    public static Task<IReadOnlyList<UsbKey>> ListAsync() =>
        Task.Run<IReadOnlyList<UsbKey>>(() => [.. UsbDrives.List().Select(d => new UsbKey(d.RootDirectory.FullName, Describe(d)))]);

    private static string Describe(DriveInfo drive)
    {
        string label = "";
        try
        {
            label = drive.VolumeLabel.Trim();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // Retirée à l'instant : le nom ne sert plus à rien.
        }

        return $"{(label.Length == 0 ? "la clé" : label)} ({drive.Name[..2]})";
    }
}
