using Avalonia;
using Avalonia.Headless;
using Preau.App.Tests;

[assembly: AvaloniaTestApplication(typeof(TestApp))]

namespace Preau.App.Tests;

public static class TestApp
{
    public static AppBuilder BuildAvaloniaApp() => AppBuilder.Configure<App>()
        .UseSkia()
        .UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false });
}
