using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Avalonia.Media;
using Avalonia.Styling;
using Preau.App.Exam;
using Preau.Core.Settings;

namespace Preau.App;

public sealed class App : Application
{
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
            new AppStart(this, desktop).Open();
        }

        base.OnFrameworkInitializationCompleted();
    }

    /// <summary>Police, espacement et thème choisis dans Réglages.</summary>
    internal void Apply(Appearance appearance)
    {
        FontFamily font = appearance.Font == FontChoice.OpenDyslexic ? Fonts.OpenDyslexic : Fonts.Luciole;
        Resources["Police"] = font;
        Resources["Interlettre"] = appearance.SpacedText ? 0.8 : 0.0;
        Resources["Interligne"] = appearance.SpacedText ? 6.0 : 0.0;
        RequestedThemeVariant = appearance.Theme switch
        {
            ThemeChoice.Light => ThemeVariant.Light,
            ThemeChoice.Dark => ThemeVariant.Dark,
            _ => ThemeVariant.Default,
        };
    }
}
