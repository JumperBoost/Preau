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
    private const uint ErrorIcon = 0x10;

    public static async Task<int> Main(string[] args)
    {
        bool isSilent = args.Contains(PreauInstaller.SilentArgument);
        PreauPaths paths = PreauPaths.Default;
        try
        {
            bool isReady = await InstallAsync(paths).ConfigureAwait(false);
            if (!isSilent)
            {
                string screens = isReady ? PreauInstaller.ManagementArgument : PreauInstaller.SetupArgument;
                Process.Start(new ProcessStartInfo(paths.App, screens) { UseShellExecute = false })?.Dispose();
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
                _ = MessageBox(0, $"Préau n'a pas pu s'installer.\n\n{e.Message}", "Préau", ErrorIcon);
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

    /// <summary>Gestion peut être ouverte pendant qu'on lance ce fichier à la main : Windows refuserait de remplacer le programme.</summary>
    private static void CloseScreens()
    {
        foreach (Process screen in Process.GetProcessesByName("Preau"))
        {
            using (screen)
            {
                if (screen.CloseMainWindow())
                {
                    screen.WaitForExit(TimeSpan.FromSeconds(10));
                }
            }
        }
    }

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
