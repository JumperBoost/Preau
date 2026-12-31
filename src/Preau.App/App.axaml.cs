using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Avalonia.Media;
using Avalonia.Styling;
using Preau.Core.Settings;

namespace Preau.App;

public sealed class App : Application
{
    private readonly PreauScreen _screen;
    private readonly PreauSettings _settings = new();

    public App()
    {
    }

    internal App(PreauScreen screen, PreauSettings settings) => (_screen, _settings) = (screen, settings);

    public override void Initialize()
    {
        AvaloniaXamlLoader.Load(this);
        Apply(new Appearance());
    }

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            desktop.ShutdownMode = ShutdownMode.OnExplicitShutdown;
            new AppStart(this, desktop, _settings).Open(_screen);
        }

        base.OnFrameworkInitializationCompleted();
    }

    /// <summary>Police, espacement et thème choisis dans Réglages.</summary>
    internal void Apply(Appearance appearance)
    {
        Fonts.Use(Resources, appearance.Font, appearance.SpacedText);
        RequestedThemeVariant = appearance.Theme switch
        {
            ThemeChoice.Light => ThemeVariant.Light,
            ThemeChoice.Dark => ThemeVariant.Dark,
            _ => ThemeVariant.Default,
        };
    }
}
