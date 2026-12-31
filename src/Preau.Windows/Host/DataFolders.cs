using System.Security.AccessControl;
using System.Security.Principal;
using Preau.Core;

namespace Preau.Windows.Host;

/// <summary>Crée les dossiers de Préau avec les bons droits.</summary>
public static class DataFolders
{
    // Le propriétaire d'un dossier peut toujours changer ses droits : c'est Windows, jamais une personne.
    private const string Owner = "O:SYG:SY";

    // Système et administrateurs : tout. Autres comptes : lire, sauf les fichiers du service.
    private const string Shared = "D:PAI(A;OICI;FA;;;SY)(A;OICI;FA;;;BA)(A;OICI;0x1200a9;;;BU)";
    private const string Private = "D:PAI(A;OICI;FA;;;SY)(A;OICI;FA;;;BA)";

    /// <summary>
    /// N'importe quel compte peut créer un dossier dans ProgramData, donc préparer celui de Préau avant son installation.
    /// Un tel dossier est mis de côté : rien de ce qu'il contient ne doit être lu. À appeler avant tout le reste.
    /// </summary>
    public static void SetAsideForeign(PreauPaths paths)
    {
        DirectoryInfo folder = new(paths.Data);
        if (!folder.Exists)
        {
            return;
        }

        SecurityIdentifier? owner = folder.GetAccessControl(AccessControlSections.Owner).GetOwner(typeof(SecurityIdentifier)) as SecurityIdentifier;
        bool isOurs = !folder.Attributes.HasFlag(FileAttributes.ReparsePoint)
            && (owner?.IsWellKnown(WellKnownSidType.LocalSystemSid) == true || owner?.IsWellKnown(WellKnownSidType.BuiltinAdministratorsSid) == true);
        if (!isOurs)
        {
            Directory.Move(paths.Data, $"{paths.Data}.ecarte-{Guid.NewGuid():N}");
        }
    }

    /// <param name="examSid">
    /// Le compte de contrôle, s'il existe : lui seul n'a pas le droit de lire les copies. L'élève les relit
    /// depuis sa session, mais ne retrouve pas un ancien contrôle pendant le suivant.
    /// </param>
    public static void Ensure(PreauPaths paths, string? examSid)
    {
        Create(paths.Data, Shared);
        Create(paths.Profiles, Shared);
        Create(paths.Extensions, Shared);
        Create(paths.Copies, examSid is null ? Private : $"D:PAI(D;OICI;FA;;;{examSid}){Shared["D:PAI".Length..]}");
        Create(paths.Internal, Private);
        if (!File.Exists(paths.BlankSheet))
        {
            using Stream source = typeof(DataFolders).Assembly.GetManifestResourceStream("feuille-vierge.odt")!;
            using FileStream target = File.Create(paths.BlankSheet);
            source.CopyTo(target);
        }
    }

    private static void Create(string path, string sddl)
    {
        DirectorySecurity security = new();
        security.SetSecurityDescriptorSddlForm(Owner + sddl);
        DirectoryInfo folder = new(path);
        if (folder.Exists)
        {
            folder.SetAccessControl(security);
        }
        else
        {
            folder.Create(security);
        }
    }
}
