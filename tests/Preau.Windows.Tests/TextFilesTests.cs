using System.Diagnostics;
using System.Runtime.InteropServices;
using Microsoft.Win32;
using Preau.Windows.Sessions;

namespace Preau.Windows.Tests;

public sealed partial class TextFilesTests
{
    private static readonly string OldNotepad = Path.Combine(Environment.SystemDirectory, "notepad.exe");

    [WindowsFact(asSystem: false)]
    public async Task A_text_file_opens_with_the_old_notepad()
    {
        // D'autres logiciels savent ouvrir ce fichier, comme LibreOffice : sans choix déjà fait, Windows demanderait lequel prendre.
        using (RegistryKey classes = Microsoft.Win32.Registry.CurrentUser.CreateSubKey(@"Software\Classes"))
        {
            classes.CreateSubKey(@"Essai.Texte\shell\open\command").SetValue(null, $"\"{Environment.SystemDirectory}\\where.exe\" \"%1\"");
            classes.CreateSubKey(@".txt\OpenWithProgids").SetValue("Essai.Texte", "");
        }

        TextFiles.UseOldNotepad();
        char[] program = new char[260];
        int length = program.Length;
        const int executable = 2;
        Assert.Equal(0, FindAssociation(0, executable, ".txt", null, program, ref length));
        Assert.Equal(OldNotepad, new string(program, 0, length - 1), ignoreCase: true);

        // Ouvert pour de vrai : Windows peut encore renvoyer l'ancien programme vers le nouveau.
        string file = Path.Combine(Path.GetTempPath(), "Essai de Préau.txt");
        await File.WriteAllTextAsync(file, "Essai");
        Process.Start(new ProcessStartInfo(file) { UseShellExecute = true })?.Dispose();
        List<string> opened = [];
        for (int i = 0; i < 40 && opened.Count == 0; i++)
        {
            await Task.Delay(500);
            foreach (Process notepad in Process.GetProcessesByName("notepad"))
            {
                using (notepad)
                {
                    opened.Add(notepad.MainModule!.FileName);
                    notepad.Kill();
                }
            }
        }

        Assert.Equal([OldNotepad], opened, StringComparer.OrdinalIgnoreCase);
    }

    [LibraryImport("shlwapi.dll", EntryPoint = "AssocQueryStringW", StringMarshalling = StringMarshalling.Utf16)]
    private static partial int FindAssociation(int flags, int wanted, string extension, string? verb, [Out] char[] value, ref int length);
}
