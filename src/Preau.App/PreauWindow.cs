using Avalonia;
using Avalonia.Controls;
using Avalonia.Platform;
using Avalonia.Threading;
using Preau.App.Notice;
using Preau.Core.Checks;

namespace Preau.App;

/// <summary>Les fenêtres ordinaires de Préau.</summary>
internal static class PreauWindow
{
    private static readonly TimeSpan RefreshInterval = TimeSpan.FromSeconds(4);

    /// <summary>Elle tient sur un petit écran : tout le dessin rapetisse avec elle.</summary>
    public static Window Create(string title, Control content, double width, double height)
    {
        Window window = new()
        {
            Title = title,
            Icon = new WindowIcon(AssetLoader.Open(new Uri("avares://Preau/Assets/preau.ico"))),
            Content = content,
            WindowStartupLocation = WindowStartupLocation.CenterScreen,
            MinWidth = width / 2,
            MinHeight = height / 2,
        };
        double scale = 1;
        if (window.Screens.Primary is { } screen)
        {
            const double part = 0.86;
            scale = Math.Min(1, Math.Min(
                screen.WorkingArea.Width / screen.Scaling * part / width,
                screen.WorkingArea.Height / screen.Scaling * part / height));
        }

        window.Width = width * scale;
        window.Height = height * scale;

        // Une case en cours de frappe s'enregistre quand on la quitte, donc aussi en fermant la fenêtre.
        window.Closing += (_, _) => window.FocusManager?.Focus(null);
        return window;
    }

    /// <summary>Redemande l'état tant que la fenêtre est ouverte et visible.</summary>
    public static void KeepFresh(this Window window, Func<Task> refresh)
    {
        DispatcherTimer timer = new() { Interval = RefreshInterval };
        timer.Tick += async (_, _) =>
        {
            if (window.WindowState != WindowState.Minimized)
            {
                await refresh();
            }
        };
        window.Closed += (_, _) => timer.Stop();
        timer.Start();
        _ = refresh();
    }

    /// <summary>L'avis en bas à droite, là où Windows met les siens. Il ne prend pas le clavier.</summary>
    public static Window CreateNotice(ProblemNotice notice, Action manage)
    {
        Window window = new()
        {
            Title = "Avis de Préau",
            WindowDecorations = WindowDecorations.None,
            SizeToContent = SizeToContent.WidthAndHeight,
            CanResize = false,
            Topmost = true,
            ShowActivated = false,
            ShowInTaskbar = false,
        };
        window.Content = new NoticeView(isManaging =>
        {
            if (isManaging)
            {
                manage();
            }

            window.Close();
        })
        { DataContext = notice };
        window.SizeChanged += (_, _) =>
        {
            if (window.Screens.Primary is { } screen)
            {
                const int gap = 18;
                PixelSize size = PixelSize.FromSize(window.Bounds.Size, screen.Scaling);
                window.Position = new PixelPoint(
                    screen.WorkingArea.Right - size.Width - (int)(gap * screen.Scaling),
                    screen.WorkingArea.Bottom - size.Height - (int)(gap * screen.Scaling));
            }
        };
        return window;
    }
}
