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

    public static async Task<int> Main()
    {
        try
        {
            PreauPaths paths = PreauPaths.Default;
            await InstallAsync(new ProgramFolder(paths.Program)).ConfigureAwait(false);
            Process.Start(new ProcessStartInfo(paths.App, PreauInstaller.SetupArgument) { UseShellExecute = false })?.Dispose();
            return 0;
        }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            _ = MessageBox(0, $"Préau n'a pas pu s'installer.\n\n{e.Message}", "Préau", ErrorIcon);
            return 1;
        }
    }

    private static async Task InstallAsync(ProgramFolder folder)
    {
        using Stream content = typeof(Program).Assembly.GetManifestResourceStream("contenu.zip")
            ?? throw new InvalidOperationException("Ce fichier d'installation est vide.");
        if (!WindowsServices.Exists(PreauHost.ServiceName))
        {
            folder.Replace(content);
            return;
        }

        LinkClient link = new();
        Reply status = await link.SendAsync(new Request { Kind = RequestKind.Status }).ConfigureAwait(false);
        if (status.Exam is { Phase: not ExamPhase.Idle })
        {
            throw new InvalidOperationException("Un contrôle est en cours. Fermer d'abord la session du compte Examen.");
        }

        if (WindowsServices.IsRunning(PreauHost.ServiceName))
        {
            WindowsServices.StopAndWait(PreauHost.ServiceName, TimeSpan.FromSeconds(30));
        }

        try
        {
            folder.Replace(content);
        }
        catch
        {
            folder.Restore();
            throw;
        }
        finally
        {
            WindowsServices.Run(PreauHost.ServiceName);
        }

        folder.Keep();
    }

    [LibraryImport("user32.dll", EntryPoint = "MessageBoxW", StringMarshalling = StringMarshalling.Utf16)]
    private static partial int MessageBox(nint window, string text, string title, uint type);
}
