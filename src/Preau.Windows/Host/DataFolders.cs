using System.Security.AccessControl;
using Preau.Core;

namespace Preau.Windows.Host;

/// <summary>Crée les dossiers de Préau avec les bons droits.</summary>
public static class DataFolders
{
    // Système et administrateurs : tout. Autres comptes : lire, sauf les fichiers du service.
    private const string Shared = "D:PAI(A;OICI;FA;;;SY)(A;OICI;FA;;;BA)(A;OICI;0x1200a9;;;BU)";
    private const string Private = "D:PAI(A;OICI;FA;;;SY)(A;OICI;FA;;;BA)";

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
        security.SetSecurityDescriptorSddlForm(sddl);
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
