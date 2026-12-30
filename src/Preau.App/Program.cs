using Avalonia;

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

        return Build().StartWithClassicDesktopLifetime(args);
    }

    public static AppBuilder Build() => AppBuilder.Configure<App>().UsePlatformDetect().LogToTrace();
}
