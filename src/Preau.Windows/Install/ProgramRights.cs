using System.Security.AccessControl;
using System.Security.Principal;
using Preau.Windows.Accounts;

namespace Preau.Windows.Install;

/// <summary>
/// Dans un contrôle, un logiciel est permis par son emplacement. Un emplacement où l'élève peut écrire laisserait donc
/// passer n'importe quel programme. Program Files l'interdit, sauf si une installation a donné trop de droits.
/// </summary>
public static class ProgramRights
{
    private const FileSystemRights Generic = (FileSystemRights)0x5000_0000; // « Tout » et « écrire », sous leur forme générale.
    private const FileSystemRights Writing = FileSystemRights.WriteData | FileSystemRights.AppendData
        | FileSystemRights.ChangePermissions | FileSystemRights.TakeOwnership | Generic;

    /// <summary>Windows, ses services, les administrateurs, et « le créateur », qui est toujours l'un d'eux ici.</summary>
    private static readonly string[] Trusted = ["S-1-5-18", "S-1-5-32-544", "S-1-3-0"];
    private const string ServicePrefix = "S-1-5-80-";
    private const string BuiltInAdministrator = "-500";

    private static readonly EnumerationOptions Everything = new() { RecurseSubdirectories = true, AttributesToSkip = FileAttributes.ReparsePoint };

    /// <param name="path">Un programme, ou le dossier d'un logiciel.</param>
    /// <returns>Le premier endroit où un compte ordinaire peut écrire, ou null.</returns>
    public static string? FindWritable(string path)
    {
        HashSet<string> administrators = [.. WindowsAccounts.List(null).Where(a => a.IsAdministrator).Select(a => a.Sid)];
        IEnumerable<string> places = Directory.Exists(path)
            ? Directory.EnumerateFileSystemEntries(path, "*", Everything).Prepend(path)
            : [Path.GetDirectoryName(path)!, path];
        return places.FirstOrDefault(p => IsWritable(p, administrators));
    }

    private static bool IsWritable(string path, HashSet<string> administrators)
    {
        const AccessControlSections sections = AccessControlSections.Access | AccessControlSections.Owner;
        FileSystemSecurity rights = Directory.Exists(path)
            ? new DirectoryInfo(path).GetAccessControl(sections)
            : new FileInfo(path).GetAccessControl(sections);
        return !IsTrusted(rights.GetOwner(typeof(SecurityIdentifier)))
            || rights.GetAccessRules(includeExplicit: true, includeInherited: true, typeof(SecurityIdentifier))
                .Cast<FileSystemAccessRule>()
                .Any(r => r.AccessControlType == AccessControlType.Allow
                    && (r.FileSystemRights & Writing) != 0
                    && !r.PropagationFlags.HasFlag(PropagationFlags.InheritOnly) // Ce que cette règle donne aux fichiers se lit sur eux.
                    && !IsTrusted(r.IdentityReference));

        bool IsTrusted(IdentityReference? who) => who is { Value: var sid }
            && (Trusted.Contains(sid) || administrators.Contains(sid)
                || sid.StartsWith(ServicePrefix, StringComparison.Ordinal) || sid.EndsWith(BuiltInAdministrator, StringComparison.Ordinal));
    }
}
