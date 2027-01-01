using System.Security.AccessControl;
using System.Security.Principal;
using Preau.Core;
using Preau.Core.Settings;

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

    public static void Ensure(PreauPaths paths)
    {
        Create(paths.Data, Shared);
        Create(paths.Profiles, Shared);
        Create(paths.Extensions, Shared);
        Create(paths.PreferencesFolder, Shared);
        foreach (string copies in (string[])[paths.Copies, paths.DeletedCopies])
        {
            Create(copies, Private + "(A;;0x1200a9;;;BU)"); // Seulement pour y passer : le dossier d'un élève ne dit pas son nom.
        }

        Create(paths.Internal, Private);
        if (!File.Exists(paths.BlankSheet))
        {
            using Stream source = typeof(DataFolders).Assembly.GetManifestResourceStream("feuille-vierge.odt")!;
            using FileStream target = File.Create(paths.BlankSheet);
            source.CopyTo(target);
        }
    }

    /// <summary>
    /// Chaque élève relit ses copies depuis son compte habituel, corbeille comprise, et seulement les siennes. Le compte de
    /// contrôle n'en lit aucune : un ancien contrôle ne ressort pas pendant le suivant.
    /// </summary>
    public static void EnsureStudents(PreauPaths paths, IEnumerable<Student> students)
    {
        foreach (Student student in students)
        {
            string sddl = student is { IsRemoved: false, AccountSid: { } sid } ? $"{Private}(A;OICI;0x1200a9;;;{sid})" : Private;
            Create(Path.Combine(paths.Copies, student.Id), sddl);
            Create(Path.Combine(paths.DeletedCopies, student.Id), sddl);
        }
    }

    /// <summary>Un dossier déplacé garde ses anciens droits, comme ses fichiers : tous prennent ceux de leur nouvel endroit.</summary>
    public static void Inherit(string path)
    {
        DirectorySecurity security = new();
        security.SetSecurityDescriptorSddlForm("D:"); // Aucun droit propre. Sans cette ligne, .NET croit n'avoir rien à écrire.
        new DirectoryInfo(path).SetAccessControl(security);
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
