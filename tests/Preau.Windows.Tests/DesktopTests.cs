using System.Diagnostics;
using System.Runtime.InteropServices;
using Microsoft.Win32;
using Preau.Windows.Sessions;

namespace Preau.Windows.Tests;

/// <summary>Ce qui demande une vraie session, avec son Bureau.</summary>
public sealed partial class DesktopTests(ITestOutputHelper output)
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

        // Dans un compte sur huit environ, Windows a déjà noté son propre choix comme connu : tout autre programme lui paraît alors nouveau.
        const string explorer = @"Software\Microsoft\Windows\CurrentVersion\";
        using (RegistryKey choice = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(explorer + @"Explorer\FileExts\.txt\UserChoice")!)
        using (RegistryKey known = Microsoft.Win32.Registry.CurrentUser.CreateSubKey(explorer + "ApplicationAssociationToasts"))
        {
            known.SetValue(choice.GetValue("ProgId") + "_.txt", 0, RegistryValueKind.DWord);
        }

        FileTypes.Keep();
        Assert.Equal(OldNotepad, FindProgram(".txt"), ignoreCase: true);

        // Ouvert pour de vrai : Windows peut encore renvoyer l'ancien programme vers le nouveau.
        string file = Path.Combine(Path.GetTempPath(), "Essai de Préau.txt");
        await File.WriteAllTextAsync(file, "Essai");
        Process.Start(new ProcessStartInfo(file) { UseShellExecute = true })?.Dispose();
        using Process? notepad = await WaitForAsync(() => Process.GetProcessesByName("notepad").FirstOrDefault());
        Assert.True(notepad is not null, "Rien ne s'est ouvert. Demande de Windows : " + Process.GetProcessesByName("OpenWith").Length);
        try
        {
            Assert.Equal(OldNotepad, notepad.MainModule!.FileName, ignoreCase: true);
            Assert.True(notepad.WaitForInputIdle(TimeSpan.FromSeconds(20)));
            Assert.Null(TitledWindows.FindUnsaved());

            // Un caractère tapé et pas enregistré : l'élève doit être prévenu avant de fermer la session.
            const uint character = 0x0102;
            nint text = FindWindowEx(notepad.MainWindowHandle, 0, "Edit", null);
            Assert.NotEqual(0, text);
            Assert.True(PostMessage(text, character, 'x', 0));
            Assert.StartsWith("Essai de Préau", await WaitForAsync(TitledWindows.FindUnsaved), StringComparison.Ordinal);
        }
        finally
        {
            notepad.Kill();
        }
    }

    [WindowsFact(asSystem: false)]
    public async Task An_image_opens_with_edge_like_a_pdf()
    {
        FileTypes.Keep();
        Assert.All(
            [".png", ".jpg", ".jpeg", ".jfif", ".gif", ".bmp", ".webp"],
            extension => Assert.EndsWith("msedge.exe", FindProgram(extension), StringComparison.OrdinalIgnoreCase));

        // Ouverte pour de vrai : d'autres applications savent le faire, comme l'Outil Capture, et Windows demanderait laquelle prendre.
        string file = Path.Combine(Path.GetTempPath(), "Essai de Préau.png");
        await File.WriteAllBytesAsync(file, Convert.FromBase64String(
            "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNk+M9QDwADhgGAWjR9awAAAABJRU5ErkJggg=="));
        Process.Start(new ProcessStartInfo(file) { UseShellExecute = true })?.Dispose();
        string? opened = await WaitForAsync(() => Process.GetProcesses().Select(p => p.ProcessName).FirstOrDefault(n => n is "msedge" or "OpenWith"));
        foreach (Process program in (Process[])[.. Process.GetProcessesByName("msedge"), .. Process.GetProcessesByName("OpenWith")])
        {
            program.Kill();
        }

        Assert.Equal("msedge", opened);
    }

    /// <summary>Ramenée ailleurs, la fenêtre garderait son bouton Retour. Seule une fenêtre fermée n'y retourne pas.</summary>
    [WindowsFact(asSystem: false)]
    public async Task A_window_on_a_forbidden_folder_closes_and_the_others_stay()
    {
        static List<nint> Windows()
        {
            List<nint> windows = [];
            for (nint window = 0; (window = FindWindowEx(0, window, "CabinetWClass", null)) != 0;)
            {
                windows.Add(window);
            }

            return windows;
        }

        string allowed = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
        Process.Start("explorer.exe", $"\"{allowed}\"")?.Dispose();
        Assert.NotNull(await WaitForAsync(() => Windows().Count == 1 ? "ouverte" : null));
        List<nint> before = Windows();
        await Task.Delay(2000);
        Assert.False(ExplorerWindows.CloseForbidden());

        Process.Start("explorer.exe", Environment.SystemDirectory)?.Dispose();
        Assert.NotNull(await WaitForAsync(() => ExplorerWindows.CloseForbidden() ? "fermée" : null));
        Assert.NotNull(await WaitForAsync(() => Windows().SequenceEqual(before) ? "seule" : null));
        Assert.False(ExplorerWindows.CloseForbidden());

        Stopwatch watch = Stopwatch.StartNew();
        for (int i = 0; i < 20; i++)
        {
            ExplorerWindows.CloseForbidden();
        }

        output.WriteLine($"Un passage, avec une fenêtre ouverte : {watch.Elapsed.TotalMilliseconds / 20:0.0} ms");
        PostMessage(before[0], 0x0010, 0, 0);
    }

    [WindowsFact(asSystem: false)]
    public void Only_the_top_of_a_window_stays()
    {
        using Process program = Process.Start(Path.Combine(Environment.SystemDirectory, "charmap.exe"));
        try
        {
            Assert.True(program.WaitForInputIdle(TimeSpan.FromSeconds(20)));
            WindowShape.KeepTop(program.MainWindowHandle, 24);
            Assert.NotEqual(0, GetWindowRgnBox(program.MainWindowHandle, out Box kept));
            Assert.Equal((0, 24), (kept.Top, kept.Bottom));
        }
        finally
        {
            program.Kill();
        }
    }

    /// <summary>Le programme que Windows prendrait au double-clic.</summary>
    private static string FindProgram(string extension)
    {
        char[] program = new char[260];
        int length = program.Length;
        const int executable = 2;
        Assert.Equal(0, FindAssociation(0, executable, extension, null, program, ref length));
        return new string(program, 0, length - 1);
    }

    private static async Task<T?> WaitForAsync<T>(Func<T?> read)
        where T : class
    {
        T? found = null;
        for (int i = 0; i < 40 && found is null; i++)
        {
            await Task.Delay(500);
            found = read();
        }

        return found;
    }

    [LibraryImport("user32.dll", EntryPoint = "FindWindowExW", StringMarshalling = StringMarshalling.Utf16)]
    private static partial nint FindWindowEx(nint parent, nint after, string kind, string? title);

    [StructLayout(LayoutKind.Sequential)]
    private struct Box
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
    }

    [LibraryImport("user32.dll")]
    private static partial int GetWindowRgnBox(nint window, out Box box);

    [LibraryImport("user32.dll", EntryPoint = "PostMessageW")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool PostMessage(nint window, uint message, nint first, nint second);

    [LibraryImport("shlwapi.dll", EntryPoint = "AssocQueryStringW", StringMarshalling = StringMarshalling.Utf16)]
    private static partial int FindAssociation(int flags, int wanted, string extension, string? verb, [Out] char[] value, ref int length);
}
