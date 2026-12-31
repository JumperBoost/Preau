using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace Preau.Windows.Sessions;

/// <summary>
/// Les fichiers .txt du compte ouvert. Le nouveau Bloc-notes corrige l'orthographe et propose une IA : l'ancien, toujours présent
/// dans Windows, ne fait ni l'un ni l'autre.
/// </summary>
public static partial class TextFiles
{
    private const string OwnType = "Preau.Texte";
    private const string Classes = @"Software\Classes";
    private const string Choice = @"Software\Microsoft\Windows\CurrentVersion\Explorer\FileExts\.txt\UserChoice";
    private const string OldNotepad = @"""%SystemRoot%\System32\notepad.exe"" ""%1""";
    private const string Known = @"Software\Microsoft\Windows\CurrentVersion\ApplicationAssociationToasts";
    private const int AssociationsChanged = 0x08000000;

    /// <summary>
    /// Sans effet si tout est déjà en place : à rappeler souvent, car Windows choisit le nouveau quelques secondes après
    /// l'ouverture d'un compte neuf, et peut le remettre à jour ensuite.
    /// </summary>
    public static void UseOldNotepad()
    {
        RegistryKey user = Microsoft.Win32.Registry.CurrentUser;
        bool isChanged = false;
        if (OpenWithOldNotepad(user, OwnType))
        {
            using RegistryKey extension = user.CreateSubKey($@"{Classes}\.txt");
            extension.SetValue(null, OwnType);
            isChanged = true;
        }

        // Dans un compte neuf, Windows a déjà choisi le nouveau. Effacer ce choix le ferait demander à chaque fichier :
        // on le garde donc, et c'est ce qu'il ouvre qui change.
        using (RegistryKey? choice = user.OpenSubKey(Choice))
        {
            if (choice?.GetValue("ProgId") is string chosen && chosen.StartsWith("AppX", StringComparison.OrdinalIgnoreCase))
            {
                isChanged |= OpenWithOldNotepad(user, chosen);
            }
        }

        MarkProgramsAsKnown(user);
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

    /// <summary>Windows demande avec quoi ouvrir un fichier dès qu'un logiciel capable de l'ouvrir lui paraît nouveau, comme LibreOffice.</summary>
    private static void MarkProgramsAsKnown(RegistryKey user)
    {
        using RegistryKey? programs = Microsoft.Win32.Registry.ClassesRoot.OpenSubKey(@".txt\OpenWithProgids");
        using RegistryKey known = user.CreateSubKey(Known);
        foreach (string program in (string[])[OwnType, .. programs?.GetValueNames() ?? []])
        {
            SetZero(known, program + "_.txt");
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
    private static bool OpenWithOldNotepad(RegistryKey user, string type)
    {
        string actions = $@"{Classes}\{type}\shell";
        using (RegistryKey? current = user.OpenSubKey($@"{actions}\open\command"))
        {
            if (current?.ValueCount == 1 && Equals(current.GetValue(null, null, RegistryValueOptions.DoNotExpandEnvironmentNames), OldNotepad))
            {
                return false;
            }
        }

        user.DeleteSubKeyTree(actions, throwOnMissingSubKey: false); // Ouvrir, modifier, imprimer : tout y mène au nouveau.
        using RegistryKey command = user.CreateSubKey($@"{actions}\open\command");
        command.SetValue(null, OldNotepad, RegistryValueKind.ExpandString);
        using RegistryKey icon = user.CreateSubKey($@"{Classes}\{type}\DefaultIcon");
        icon.SetValue(null, @"%SystemRoot%\System32\imageres.dll,-102", RegistryValueKind.ExpandString);
        return true;
    }

    [LibraryImport("shell32.dll", EntryPoint = "SHChangeNotify")]
    private static partial void ChangeNotify(int change, uint flags, nint first, nint second);
}
