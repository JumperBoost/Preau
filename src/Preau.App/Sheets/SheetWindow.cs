using Avalonia.Controls;
using Avalonia.Platform;

namespace Preau.App.Sheets;

/// <summary>La fenêtre d'une feuille. Elle tient sur un petit écran : tout le dessin rapetisse avec elle.</summary>
internal static class SheetWindow
{
    private const double Width = 1280;
    private const double Height = 720;

    public static Window Create(string title, SheetFlow flow)
    {
        Window window = new()
        {
            Title = title,
            Icon = new WindowIcon(AssetLoader.Open(new Uri("avares://Preau/Assets/preau.ico"))),
            Content = new SheetView { DataContext = flow },
            WindowStartupLocation = WindowStartupLocation.CenterScreen,
            MinWidth = Width / 2,
            MinHeight = Height / 2,
        };
        double scale = 1;
        if (window.Screens.Primary is { } screen)
        {
            const double part = 0.86;
            scale = Math.Min(1, Math.Min(
                screen.WorkingArea.Width / screen.Scaling * part / Width,
                screen.WorkingArea.Height / screen.Scaling * part / Height));
        }

        window.Width = Width * scale;
        window.Height = Height * scale;
        window.Closing += (_, e) => e.Cancel = !flow.CanLeave && !e.IsProgrammatic;
        flow.Finished += (_, _) => window.Close();
        return window;
    }
}
