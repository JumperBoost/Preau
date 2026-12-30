using System.Diagnostics;
using System.Runtime.InteropServices;
using Preau.Core;
using Preau.Core.Link;
using Preau.Core.Sessions;
using Preau.Windows.Host;
using Preau.Windows.Install;
using Preau.Windows.Services;

namespace Preau.Setup;

/// <summary>
/// Le fichier que l'on télécharge. Il range le programme dans Program Files, puis laisse Préau montrer ses écrans.
/// Sert aussi à passer à une version plus récente : les réglages et les copies ne bougent pas.
/// </summary>
internal static partial class Program
{
    // Une erreur, devant les autres fenêtres : MB_ICONERROR, MB_SETFOREGROUND et MB_TOPMOST.
    private const uint ErrorInFront = 0x10 | 0x10000 | 0x40000;

    public static async Task<int> Main(string[] args)
    {
        bool isSilent = args.Contains(PreauInstaller.SilentArgument);
        PreauPaths paths = PreauPaths.Default;
        try
        {
            bool isReady = await InstallAsync(paths).ConfigureAwait(false);
            if (!isSilent)
            {
                Open(paths, isReady ? PreauInstaller.ManagementArgument : PreauInstaller.SetupArgument);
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
                    Open(paths, PreauInstaller.ManagementArgument);
                }
            }

            return 1;
        }
    }

    /// <returns>Vrai si Préau était déjà là, compte de contrôle compris.</returns>
    private static async Task<bool> InstallAsync(PreauPaths paths)
    {
        ProgramFolder folder = new(paths.Program);
        using Stream content = typeof(Program).Assembly.GetManifestResourceStream("contenu.zip")
            ?? throw new InvalidOperationException("Ce fichier d'installation est vide.");
        if (!WindowsServices.Exists(PreauHost.ServiceName))
        {
            folder.Replace(content);
            return false;
        }

        Reply status = await new LinkClient().SendAsync(new Request { Kind = RequestKind.Status }).ConfigureAwait(false);
        if (status.Exam is { Phase: not ExamPhase.Idle })
        {
            throw new InvalidOperationException("Un contrôle est en cours. Fermer d'abord la session du compte Examen.");
        }

        CloseScreens();
        Stop();
        try
        {
            folder.Replace(content);
            WindowsServices.Run(PreauHost.ServiceName);
            await PreauInstaller.WaitForServiceAsync().ConfigureAwait(false);
        }
        catch
        {
            // Une version qui ne démarre pas ne remplace jamais celle qui marchait.
            Stop();
            folder.Restore();
            WindowsServices.Run(PreauHost.ServiceName);
            throw;
        }

        folder.Keep();
        new PreauInstaller(paths).Register();
        return status.Installed;
    }

    /// <summary>
    /// Préau peut être ouvert pendant qu'on lance ce fichier à la main, même dans la session d'une autre personne :
    /// Windows refuserait de remplacer le programme. Aucun contrôle n'est en cours, c'est déjà vérifié.
    /// </summary>
    private static void CloseScreens()
    {
        foreach (Process screen in Process.GetProcessesByName("Preau"))
        {
            using (screen)
            {
                try
                {
                    // Une fenêtre d'une autre session ne reçoit pas cette demande.
                    if (!screen.CloseMainWindow() || !screen.WaitForExit(TimeSpan.FromSeconds(10)))
                    {
                        screen.Kill();
                        screen.WaitForExit(TimeSpan.FromSeconds(10));
                    }
                }
                catch (InvalidOperationException)
                {
                    // Fermé entre-temps.
                }
            }
        }
    }

    private static void Open(PreauPaths paths, string screens) =>
        Process.Start(new ProcessStartInfo(paths.App, screens) { UseShellExecute = false })?.Dispose();

    /// <summary>Windows répond en anglais quand un fichier est encore utilisé.</summary>
    private static string Explain(Exception problem) => problem is IOException or UnauthorizedAccessException
        ? $"Un fichier de Préau est encore ouvert. Redémarrer le PC, puis relancer ce fichier.\n\n({problem.Message})"
        : problem.Message;

    private static void Stop()
    {
        if (WindowsServices.IsRunning(PreauHost.ServiceName))
        {
            WindowsServices.StopAndWait(PreauHost.ServiceName, TimeSpan.FromSeconds(30));
        }
    }

    [LibraryImport("user32.dll", EntryPoint = "MessageBoxW", StringMarshalling = StringMarshalling.Utf16)]
    private static partial int MessageBox(nint window, string text, string title, uint type);
}
