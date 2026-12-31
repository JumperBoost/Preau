using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace Preau.Windows.Sessions;

/// <summary>
/// Ce qui s'ouvre au double-clic dans le compte ouvert, quand Windows choisirait un logiciel fermé pendant un contrôle.
/// Le nouveau Bloc-notes corrige l'orthographe et propose une IA : l'ancien, toujours présent dans Windows, ne fait ni l'un ni l'autre.
/// Photos sait retoucher et partager : Edge montre une image, comme il montre un PDF.
/// </summary>
public static partial class FileTypes
{
    private const string Classes = @"Software\Classes";
    private const string Choices = @"Software\Microsoft\Windows\CurrentVersion\Explorer\FileExts";
    private const string Known = @"Software\Microsoft\Windows\CurrentVersion\ApplicationAssociationToasts";
    private const string StoreApps = @"SOFTWARE\Classes\Local Settings\Software\Microsoft\Windows\CurrentVersion\AppModel\PackageRepository\Extensions\windows.fileTypeAssociation";
    private const string EdgeCommand = @"SOFTWARE\Classes\MSEdgePDF\shell\open\command";
    private const int AssociationsChanged = 0x08000000;

    private static readonly FileOpener Notepad = new(
        "Preau.Texte", @"""%SystemRoot%\System32\notepad.exe"" ""%1""", @"%SystemRoot%\System32\imageres.dll,-102", [".txt"]);

    /// <summary>
    /// Sans effet si tout est déjà en place : à rappeler souvent, car Windows fait son choix quelques secondes après
    /// l'ouverture d'un compte neuf, et peut le remettre à jour ensuite.
    /// </summary>
    public static void Keep()
    {
        RegistryKey user = Microsoft.Win32.Registry.CurrentUser;
        bool isChanged = Keep(user, Notepad);
        using (RegistryKey? edge = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(EdgeCommand))
        {
            if (edge?.GetValue(null) is string command)
            {
                isChanged |= Keep(user, new(
                    "Preau.Image", command, @"%SystemRoot%\System32\imageres.dll,-72", [".png", ".jpg", ".jpeg", ".jfif", ".gif", ".bmp", ".webp"]));
            }
        }

        using (RegistryKey notepad = user.CreateSubKey(@"Software\Microsoft\Notepad"))
        {
            SetZero(notepad, "ShowStoreBanner"); // Sinon il propose sans cesse d'installer le nouveau.
        }

        // Tant que ce raccourci existe, Windows ouvre le nouveau même quand on lui demande l'ancien par son chemin.
        File.Delete(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), @"Microsoft\WindowsApps\notepad.exe"));
        if (isChanged)
        {
            ChangeNotify(AssociationsChanged, 0, 0, 0);
        }
    }

    /// <returns>Faux si tout était déjà en place.</returns>
    private static bool Keep(RegistryKey user, FileOpener opener)
    {
        bool isNew = Redirect(user, opener.Type, opener);
        bool isChanged = isNew;
        foreach (string extension in opener.Extensions)
        {
            if (isNew)
            {
                using RegistryKey own = user.CreateSubKey($@"{Classes}\{extension}");
                own.SetValue(null, opener.Type);
            }

            // Dans un compte neuf, Windows a déjà choisi. Effacer ce choix le ferait demander à chaque fichier :
            // on le garde donc, et c'est ce qu'il ouvre qui change.
            using (RegistryKey? choice = user.OpenSubKey($@"{Choices}\{extension}\UserChoice"))
            {
                if (choice?.GetValue("ProgId") is string chosen && chosen.StartsWith("AppX", StringComparison.OrdinalIgnoreCase))
                {
                    isChanged |= Redirect(user, chosen, opener);
                }
            }

            MarkProgramsAsKnown(user, opener.Type, extension);
        }

        return isChanged;
    }

    /// <summary>Windows demande avec quoi ouvrir un fichier dès qu'un logiciel capable de l'ouvrir lui paraît nouveau, comme LibreOffice ou l'Outil Capture.</summary>
    private static void MarkProgramsAsKnown(RegistryKey user, string type, string extension)
    {
        using RegistryKey? programs = Microsoft.Win32.Registry.ClassesRoot.OpenSubKey($@"{extension}\OpenWithProgids");
        using RegistryKey? apps = Microsoft.Win32.Registry.LocalMachine.OpenSubKey($@"{StoreApps}\{extension}");
        using RegistryKey known = user.CreateSubKey(Known);
        foreach (string program in (string[])[type, .. programs?.GetValueNames() ?? [], .. apps?.GetSubKeyNames() ?? []])
        {
            SetZero(known, $"{program}_{extension}");
        }
    }

    private static void SetZero(RegistryKey key, string name)
    {
        if (key.GetValue(name) is not 0)
        {
            key.SetValue(name, 0, RegistryValueKind.DWord);
        }
    }

    /// <returns>Faux si c'était déjà le cas.</returns>
    private static bool Redirect(RegistryKey user, string type, FileOpener opener)
    {
        string actions = $@"{Classes}\{type}\shell";
        using (RegistryKey? current = user.OpenSubKey($@"{actions}\open\command"))
        {
            if (current?.ValueCount == 1 && Equals(current.GetValue(null, null, RegistryValueOptions.DoNotExpandEnvironmentNames), opener.Command))
            {
                return false;
            }
        }

        user.DeleteSubKeyTree(actions, throwOnMissingSubKey: false); // Ouvrir, modifier, imprimer : tout y mène au logiciel fermé.
        using RegistryKey command = user.CreateSubKey($@"{actions}\open\command");
        command.SetValue(null, opener.Command, RegistryValueKind.ExpandString);
        using RegistryKey icon = user.CreateSubKey($@"{Classes}\{type}\DefaultIcon");
        icon.SetValue(null, opener.Icon, RegistryValueKind.ExpandString);
        return true;
    }

    [LibraryImport("shell32.dll", EntryPoint = "SHChangeNotify")]
    private static partial void ChangeNotify(int change, uint flags, nint first, nint second);

    /// <param name="Type">Le nom donné à Windows pour ces fichiers.</param>
    /// <param name="Command">Ce qui les ouvre. « %1 » est le fichier.</param>
    private sealed record FileOpener(string Type, string Command, string Icon, IReadOnlyList<string> Extensions);
}
