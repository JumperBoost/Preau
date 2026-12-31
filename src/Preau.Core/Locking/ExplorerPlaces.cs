namespace Preau.Core.Locking;

/// <summary>
/// Où l'élève peut aller avec l'Explorateur pendant un contrôle : ses dossiers et les clés. Windows sait cacher
/// le disque du PC, mais pas l'interdire sans casser aussi « Enregistrer sous ».
/// </summary>
public static class ExplorerPlaces
{
    // Le panneau de configuration, ses deux vues, le centre réseau et les cartes réseau.
    private static readonly string[] Refused =
    [
        "::{26EE0668-A00A-44D7-9371-BEB064C98683}", "::{21EC2020-3AEA-1069-A2DD-08002B30309D}",
        "::{8E908FC9-BECC-40F6-915B-F4CA0E70D03D}", "::{7007ACC7-3202-11D1-AAD2-00805FC1270E}",
    ];

    /// <param name="place">Un chemin, ou un lieu de Windows comme « ::{20D04FE0-…} » pour « Ce PC ».</param>
    /// <param name="systemDrive">« C:\ ».</param>
    /// <param name="profile">Le dossier du compte de contrôle.</param>
    public static bool IsAllowed(string place, string systemDrive, string profile)
    {
        if (place.StartsWith(@"\\", StringComparison.Ordinal) || Refused.Any(r => place.Contains(r, StringComparison.OrdinalIgnoreCase)))
        {
            return false;
        }

        // Une clé, un téléphone, « Ce PC » ou la corbeille : rien du disque du PC.
        return !IsUnder(place, systemDrive) || (IsUnder(place, profile) && !IsUnder(place, profile.TrimEnd('\\') + @"\AppData"));
    }

    private static bool IsUnder(string place, string folder) =>
        (place.TrimEnd('\\') + "\\").StartsWith(folder.TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase);
}
