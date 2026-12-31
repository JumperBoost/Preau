using Avalonia;
using Preau.Core;
using Preau.Core.Settings;
using Preau.Core.Storage;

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

        PreauSettings settings = new JsonStore<PreauSettings>(PreauPaths.Default.Settings, PreauJsonContext.Default.PreauSettings).Read() ?? new();
        return ScreenChoice.Make(args.FirstOrDefault(), settings) is { } screen
            ? AppBuilder.Configure(() => new App(screen, settings)).UsePlatformDetect().LogToTrace().StartWithClassicDesktopLifetime(args)
            : 0;
    }
}
