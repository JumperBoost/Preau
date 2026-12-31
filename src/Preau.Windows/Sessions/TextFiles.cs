using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace Preau.Windows.Sessions;

/// <summary>
/// Les fichiers .txt du compte ouvert. Le nouveau Bloc-notes corrige l'orthographe et propose une IA : l'ancien, toujours présent
/// dans Windows, ne fait ni l'un ni l'autre. Retirer le nouveau ne suffit pas, Windows demanderait avec quoi ouvrir le fichier.
/// </summary>
public static partial class TextFiles
{
    private const string TypeName = "Preau.Texte";
    private const string Classes = @"Software\Classes";
    private const string Choices = @"Software\Microsoft\Windows\CurrentVersion\Explorer\FileExts\.txt";
    private const int AssociationsChanged = 0x08000000;

    public static void UseOldNotepad()
    {
        UserPackages.Remove(UserPackages.Notepad);
        RegistryKey user = Microsoft.Win32.Registry.CurrentUser;
        using (RegistryKey command = user.CreateSubKey($@"{Classes}\{TypeName}\shell\open\command"))
        {
            command.SetValue(null, @"""%SystemRoot%\System32\notepad.exe"" ""%1""", RegistryValueKind.ExpandString);
        }

        using (RegistryKey type = user.CreateSubKey($@"{Classes}\{TypeName}"))
        {
            type.SetValue(null, "Fichier texte");
            using RegistryKey icon = type.CreateSubKey("DefaultIcon");
            icon.SetValue(null, @"%SystemRoot%\System32\imageres.dll,-102", RegistryValueKind.ExpandString);
        }

        using (RegistryKey extension = user.CreateSubKey($@"{Classes}\.txt"))
        {
            extension.SetValue(null, TypeName);
        }

        try
        {
            // Un choix déjà fait, par Windows ou par quelqu'un, passerait avant. Windows permet de l'effacer, pas de le changer.
            foreach (string choice in new[] { "UserChoice", @"UserChoiceLatest\ProgId", "UserChoiceLatest" })
            {
                user.DeleteSubKey($@"{Choices}\{choice}", throwOnMissingSubKey: false);
            }
        }
        finally
        {
            ChangeNotify(AssociationsChanged, 0, 0, 0);
        }

        // Tant que ce raccourci existe, Windows ouvre le nouveau même quand on lui demande l'ancien par son chemin.
        File.Delete(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), @"Microsoft\WindowsApps\notepad.exe"));
    }

    [LibraryImport("shell32.dll", EntryPoint = "SHChangeNotify")]
    private static partial void ChangeNotify(int change, uint flags, nint first, nint second);
}
