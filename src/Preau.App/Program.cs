using Avalonia;
using Preau.Core;
using Preau.Core.Link;
using Preau.Core.Settings;
using Preau.Core.Storage;
using Preau.Windows.Host;

namespace Preau.App;

internal static class Program
{
    [STAThread]
    public static int Main(string[] args)
    {
        // Windows garde ouvert le dossier où un programme démarre : Préau ne pourrait plus se retirer ni se mettre à jour.
        if (OperatingSystem.IsWindows())
        {
            Environment.CurrentDirectory = Environment.SystemDirectory;
        }

        AppDomain.CurrentDomain.UnhandledException += (_, e) => ReportCrash(e.ExceptionObject);
        if (args is [PreauHost.PageArgument, string page])
        {
            Browser.Open(page);
            return 0;
        }

        PreauSettings settings = new JsonStore<PreauSettings>(PreauPaths.Default.Settings, PreauJsonContext.Default.PreauSettings).Read() ?? new();
        return ScreenChoice.Make(args.FirstOrDefault(), settings) is { } screen
            ? AppBuilder.Configure(() => new App(screen, settings)).UsePlatformDetect().LogToTrace().StartWithClassicDesktopLifetime(args)
            : 0;
    }

    /// <summary>Windows ne garde que le numéro de l'erreur. Le journal du service en gardera la cause.</summary>
    private static void ReportCrash(object error) =>
        new LinkClient().SendAsync(new Request { Kind = RequestKind.ReportCrash, Crash = error.ToString() }, TimeSpan.FromSeconds(3)).Wait();
}
