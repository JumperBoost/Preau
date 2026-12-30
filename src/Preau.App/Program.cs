using Avalonia;

namespace Preau.App;

internal static class Program
{
    [STAThread]
    public static int Main(string[] args) => Build().StartWithClassicDesktopLifetime(args);

    public static AppBuilder Build() => AppBuilder.Configure<App>().UsePlatformDetect().LogToTrace();
}
