using System.Security.AccessControl;
using System.Security.Principal;
using Preau.Core.Changes;

namespace Preau.Windows.Accounts;

/// <summary>
/// « Documents publics » et ses voisins. L'élève peut y poser un cours depuis sa session habituelle :
/// le compte de contrôle n'y a pas accès, ni en lecture ni en écriture. Le Bureau public y est aussi, avec ses raccourcis.
/// </summary>
internal static class PublicFolder
{
    private static DirectoryInfo Folder => new(Environment.GetEnvironmentVariable("PUBLIC") ?? @"C:\Users\Public");

    public static void Close(string sid, ChangeJournal journal)
    {
        journal.Record(new SystemChange { Kind = ChangeKind.PublicFolder, Target = sid });
        DirectorySecurity rights = Folder.GetAccessControl();
        if (!HasRule(rights, sid))
        {
            rights.AddAccessRule(Refusal(sid));
            Folder.SetAccessControl(rights);
        }
    }

    public static void Reopen(string sid)
    {
        DirectorySecurity rights = Folder.GetAccessControl();
        if (HasRule(rights, sid))
        {
            rights.RemoveAccessRuleSpecific(Refusal(sid));
            Folder.SetAccessControl(rights);
        }
    }

    private static bool HasRule(DirectorySecurity rights, string sid) => rights
        .GetAccessRules(includeExplicit: true, includeInherited: false, typeof(SecurityIdentifier))
        .Cast<FileSystemAccessRule>()
        .Any(r => r.AccessControlType == AccessControlType.Deny && r.IdentityReference.Value == sid);

    private static FileSystemAccessRule Refusal(string sid) => new(
        new SecurityIdentifier(sid),
        FileSystemRights.FullControl,
        InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit,
        PropagationFlags.None,
        AccessControlType.Deny);
}
