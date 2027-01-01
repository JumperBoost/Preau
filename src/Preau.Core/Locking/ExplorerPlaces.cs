namespace Preau.Core.Locking;

/// <summary>
/// Où l'élève peut aller avec l'Explorateur pendant un contrôle : ses dossiers et les clés. Windows sait cacher
/// le disque du PC, mais pas l'interdire sans casser aussi « Enregistrer sous ».
/// </summary>
public static class ExplorerPlaces
{
    // Des lieux de Windows qui mènent à ses réglages ou à des programmes. Ils s'ouvrent aussi en tapant leur nom.
    private static readonly string[] Refused =
    [
        "::{26EE0668-A00A-44D7-9371-BEB064C98683}", // Panneau de configuration, par catégories
        "::{21EC2020-3AEA-1069-A2DD-08002B30309D}", // Panneau de configuration, en icônes
        "::{ED7BA470-8E54-465E-825C-99712043E01C}", // Toutes ses tâches
        "::{8E908FC9-BECC-40F6-915B-F4CA0E70D03D}", // Centre réseau
        "::{7007ACC7-3202-11D1-AAD2-00805FC1270E}", // Cartes réseau
        "::{7B81BE6A-CE2B-4676-A29E-EB907A5126C5}", // Programmes et fonctionnalités
        "::{D20EA4E1-3957-11D2-A40B-0C5020524153}", // Outils Windows
        "::{4234D49B-0245-4DF3-B780-3893943456E1}", // Toutes les applications
        "::{F02C1A0D-BE21-4350-88B0-7367FC96EF3C}", // Réseau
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
