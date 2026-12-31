using System.Diagnostics;
using System.IO.Compression;
using System.Runtime.InteropServices;
using System.Security.AccessControl;
using Preau.Core;
using Preau.Core.Link;
using Preau.Core.Sessions;
using Preau.Windows.Host;
using Preau.Windows.Install;
using Preau.Windows.Services;

namespace Preau.Setup;

/// <summary>
/// Le fichier que l'on télécharge. La première fois, il déplie Préau dans un dossier provisoire et montre ses écrans :
/// rien n'est installé avant le bouton « Installer ». Ensuite, il remplace la version en place par la sienne, sans toucher
/// aux réglages ni aux copies.
/// </summary>
internal static partial class Program
{
    // Une erreur, devant les autres fenêtres : MB_ICONERROR, MB_SETFOREGROUND et MB_TOPMOST.
    private const uint ErrorInFront = 0x10 | 0x10000 | 0x40000;

    // Le programme déplié va être lancé avec tous les droits : seuls Windows et les administrateurs peuvent y toucher.
    private const string Private = "D:PAI(A;OICI;FA;;;SY)(A;OICI;FA;;;BA)";

    public static async Task<int> Main(string[] args)
    {
        bool isSilent = args.Contains(PreauInstaller.SilentArgument);
        PreauPaths paths = PreauPaths.Default;
        try
        {
            using Stream content = typeof(Program).Assembly.GetManifestResourceStream("contenu.zip")
                ?? throw new InvalidOperationException("Ce fichier d'installation est vide.");
            Reply status = await ReadStatusAsync().ConfigureAwait(false);
            if (!isSilent && !status.Installed)
            {
                ShowSetup(content);
                return 0;
            }

            if (status.Exam is { Phase: not ExamPhase.Idle })
            {
                throw new InvalidOperationException("Un contrôle est en cours. Fermer d'abord la session du compte Examen.");
            }

            PreauInstaller installer = new(paths);
            await installer.PutProgramAsync(folder => folder.Replace(content)).ConfigureAwait(false);
            installer.RegisterVersion();
            if (!isSilent)
            {
                OpenManagement(paths);
            }

            return 0;
        }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            if (isSilent)
            {
                new ServiceLog(paths.Log).Write($"Mise à jour abandonnée, la version d'avant reste : {e.Message}");
            }
            else
            {
                _ = MessageBox(0, $"Préau n'a pas pu s'installer.\n\n{Explain(e)}", "Préau", ErrorInFront);
                if (WindowsServices.Exists(PreauHost.ServiceName) && File.Exists(paths.App))
                {
                    OpenManagement(paths);
                }
            }

            return 1;
        }
    }

    private static async Task<Reply> ReadStatusAsync() => WindowsServices.Exists(PreauHost.ServiceName)
        ? await new LinkClient().SendAsync(new Request { Kind = RequestKind.Status }).ConfigureAwait(false)
        : Reply.Failure("Préau n'est pas installé.");

    /// <summary>Montre les écrans depuis un dossier provisoire, et l'efface quand ils se ferment.</summary>
    private static void ShowSetup(Stream content)
    {
        string windows = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
        DirectoryInfo folder = new(Path.Combine(windows, "Temp", $"Preau-Installation-{Guid.NewGuid():N}"));
        DirectorySecurity rights = new();
        rights.SetSecurityDescriptorSddlForm(Private);
        folder.Create(rights);
        try
        {
            ZipFile.ExtractToDirectory(content, folder.FullName);
            using Process screens = Process.Start(new ProcessStartInfo(Path.Combine(folder.FullName, "Preau.exe"), PreauInstaller.SetupArgument) { UseShellExecute = false })!;
            screens.WaitForExit();
        }
        finally
        {
            TryDelete(folder);
        }
    }

    /// <summary>Windows et l'antivirus gardent un programme quelques instants après sa fermeture.</summary>
    private static void TryDelete(DirectoryInfo folder)
    {
        for (int attempt = 0; attempt < 10; attempt++)
        {
            try
            {
                folder.Delete(recursive: true);
                return;
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                Thread.Sleep(500);
            }
        }
    }

    private static void OpenManagement(PreauPaths paths) =>
        Process.Start(new ProcessStartInfo(paths.App, PreauInstaller.ManagementArgument) { UseShellExecute = false })?.Dispose();

    /// <summary>Windows répond en anglais quand un fichier est encore utilisé.</summary>
    private static string Explain(Exception problem) => problem is IOException or UnauthorizedAccessException
        ? $"Un fichier de Préau est encore ouvert. Redémarrer le PC, puis relancer ce fichier.\n\n({problem.Message})"
        : problem.Message;

    [LibraryImport("user32.dll", EntryPoint = "MessageBoxW", StringMarshalling = StringMarshalling.Utf16)]
    private static partial int MessageBox(nint window, string text, string title, uint type);
}
