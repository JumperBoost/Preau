using System.Runtime.InteropServices;
using System.Security.AccessControl;
using System.Security.Principal;
using Preau.Core;
using Preau.Windows.Storage;

namespace Preau.Windows.Accounts;

/// <summary>
/// Les endroits du PC où un élève peut préparer un cours, puis le rouvrir pendant le contrôle en tapant son chemin :
/// « Documents publics », un dossier à la racine du disque, un autre disque, ProgramData. Le compte de contrôle n'y a pas accès.
/// </summary>
internal static partial class ClosedPlaces
{
    // Tout le monde peut y écrire, et le compte de contrôle doit pouvoir y lire : seuls les documents d'une personne sont fermés.
    private static readonly string[] NeededFolders =
    [
        Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
        .. new[] { "Tasks", "tracing", @"System32\spool\drivers\color" }
            .Select(f => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), f)),
    ];

    private static readonly HashSet<string> Documents = new(StringComparer.OrdinalIgnoreCase)
    {
        ".odt", ".ott", ".fodt", ".ods", ".odp", ".odg", ".doc", ".docx", ".docm", ".rtf", ".txt", ".md", ".csv", ".xls", ".xlsx", ".ppt", ".pptx",
        ".pdf", ".epub", ".htm", ".html", ".mht", ".mhtml", ".jpg", ".jpeg", ".png", ".gif", ".bmp", ".webp", ".svg", ".tif", ".tiff",
        ".ggb", ".ggt",
    };

    private static string PublicFolder => Environment.GetEnvironmentVariable("PUBLIC") ?? @"C:\Users\Public";

    /// <summary>
    /// Windows y met les raccourcis de tous les comptes : Préau, et chaque logiciel du PC. Ses droits sont à part, et passeraient
    /// avant le refus posé sur le dossier public. Préau pose lui-même les raccourcis du contrôle.
    /// </summary>
    private static string PublicDesktop => Environment.GetFolderPath(Environment.SpecialFolder.CommonDesktopDirectory);

    /// <summary>Les clés et les disques USB n'y sont pas : le professeur peut y donner un sujet.</summary>
    public static IReadOnlyList<string> List()
    {
        string[] usb = [.. UsbDrives.List().Select(d => d.Name)];
        IEnumerable<string> disks = DriveInfo.GetDrives()
            .Where(d => d is { DriveType: DriveType.Fixed, IsReady: true, DriveFormat: "NTFS" or "ReFS" } && !usb.Contains(d.Name))
            .Select(d => d.Name);
        return [PublicDesktop, .. NeededFolders.Where(Directory.Exists), PublicFolder, .. disks]; // Le Bureau d'abord : l'élève le voit en arrivant.
    }

    /// <summary>Un dossier fermé en entier le reste, avec ce qu'on y ajoute. Dans les autres, un document peut arriver à tout moment.</summary>
    public static bool IsClosed(string sid, string place) =>
        !NeededFolders.Contains(place) && Refusals(new DirectoryInfo(place).GetAccessControl(), sid).Any();

    /// <summary>Peut être long : Windows reporte le refus sur tout ce que contient un dossier.</summary>
    public static void Close(string sid, string place)
    {
        if (NeededFolders.Contains(place))
        {
            ChangeDocuments(place, rights =>
            {
                if (rights.GetOwner(typeof(SecurityIdentifier))?.Value is not { } owner || owner == sid || !IsPerson(owner) || Refusals(rights, sid).Any())
                {
                    return false;
                }

                rights.AddAccessRule(Refusal(sid, InheritanceFlags.None, PropagationFlags.None));
                return true;
            });
            return;
        }

        DirectoryInfo folder = new(place);
        DirectorySecurity all = folder.GetAccessControl();
        RemoveRefusals(all, sid); // Reposé même s'il y est : le PC a pu s'éteindre avant la fin.
        all.AddAccessRule(Refusal(
            sid, InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit, HasAccounts(place) ? PropagationFlags.InheritOnly : PropagationFlags.None));
        folder.SetAccessControl(all);
    }

    public static void Reopen(string sid, string place)
    {
        DirectoryInfo folder = new(place);
        if (!folder.Exists)
        {
            return; // Un disque retiré du PC.
        }

        if (NeededFolders.Contains(place))
        {
            ChangeDocuments(place, rights => RemoveRefusals(rights, sid));
            return;
        }

        DirectorySecurity all = folder.GetAccessControl();
        if (RemoveRefusals(all, sid))
        {
            folder.SetAccessControl(all);
        }
    }

    /// <summary>Le reste du PC passe avant ce travail : l'élève est peut-être en train d'ouvrir LibreOffice.</summary>
    public static void RunQuietly(Action action)
    {
        const int begin = 0x10000;
        const int end = 0x20000;
        SetThreadPriority(GetCurrentThread(), begin);
        try
        {
            action();
        }
        finally
        {
            SetThreadPriority(GetCurrentThread(), end);
        }
    }

    private static void ChangeDocuments(string folder, Func<FileSecurity, bool> change)
    {
        string own = PreauPaths.Default.Data + "\\"; // Préau y règle lui-même qui lit quoi.
        EnumerationOptions everywhere = new() { RecurseSubdirectories = true, AttributesToSkip = FileAttributes.ReparsePoint };
        foreach (FileInfo file in new DirectoryInfo(folder).EnumerateFiles("*", everywhere)
            .Where(f => Documents.Contains(f.Extension) && !f.FullName.StartsWith(own, StringComparison.OrdinalIgnoreCase)))
        {
            try
            {
                FileSecurity rights = file.GetAccessControl();
                if (change(rights))
                {
                    file.SetAccessControl(rights);
                }
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                // Effacé entre-temps, ou protégé par un autre programme : les suivants comptent autant.
            }
        }
    }

    private static IEnumerable<FileSystemAccessRule> Refusals(FileSystemSecurity rights, string sid) => rights
        .GetAccessRules(includeExplicit: true, includeInherited: false, typeof(SecurityIdentifier))
        .Cast<FileSystemAccessRule>()
        .Where(r => r.AccessControlType == AccessControlType.Deny && r.IdentityReference.Value == sid);

    private static bool RemoveRefusals(FileSystemSecurity rights, string sid)
    {
        FileSystemAccessRule[] rules = [.. Refusals(rights, sid)];
        Array.ForEach(rules, rights.RemoveAccessRuleSpecific);
        return rules.Length > 0;
    }

    private static FileSystemAccessRule Refusal(string sid, InheritanceFlags inheritance, PropagationFlags propagation) =>
        new(new SecurityIdentifier(sid), FileSystemRights.FullControl, inheritance, propagation, AccessControlType.Deny);

    /// <summary>
    /// À la racine du disque de Windows, seul le contenu est refusé. Windows, Program Files et Users ont leurs propres droits
    /// et n'en héritent pas : le compte de contrôle marche comme avant.
    /// </summary>
    private static bool HasAccounts(string place) =>
        place == Path.GetPathRoot(PublicFolder) || place == Path.GetPathRoot(Environment.SystemDirectory);

    /// <summary>Un compte du PC ou d'une école, pas Windows ni un programme installé.</summary>
    private static bool IsPerson(string sid) =>
        sid.StartsWith("S-1-5-21-", StringComparison.Ordinal) || sid.StartsWith("S-1-12-1-", StringComparison.Ordinal);

    [LibraryImport("kernel32.dll")]
    private static partial nint GetCurrentThread();

    [LibraryImport("kernel32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool SetThreadPriority(nint thread, int priority);
}
