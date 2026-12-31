using Avalonia;
using Avalonia.Controls;
using Avalonia.Platform;
using Avalonia.Threading;
using Preau.App.Notice;
using Preau.Core.Checks;
using Preau.Core.Link;
using Preau.Core.Sessions;

namespace Preau.App;

/// <summary>Les fenêtres ordinaires de Préau.</summary>
internal static class PreauWindow
{
    private static readonly TimeSpan RefreshInterval = TimeSpan.FromSeconds(4);

    /// <summary>Elle s'ouvre à la taille de son dessin, ou de l'écran s'il est plus petit.</summary>
    public static Window Create(string title, Control content, double width, double height)
    {
        const double smallestWidth = 760;
        const double smallestHeight = 460;
        const double shareOfScreen = 0.94;
        Window window = new()
        {
            Title = title,
            Icon = new WindowIcon(AssetLoader.Open(new Uri("avares://Preau/Assets/preau.ico"))),
            Content = content,
            WindowStartupLocation = WindowStartupLocation.CenterScreen,
            MinWidth = smallestWidth,
            MinHeight = smallestHeight,
            Width = width,
            Height = height,
        };
        if (window.Screens.Primary is { } screen)
        {
            Size room = screen.WorkingArea.Size.ToSize(screen.Scaling) * shareOfScreen;
            window.MinWidth = Math.Min(smallestWidth, room.Width);
            window.MinHeight = Math.Min(smallestHeight, room.Height);
            window.Width = Math.Min(width, room.Width);
            window.Height = Math.Min(height, room.Height);
        }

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

    /// <summary>
    /// Ferme l'avis « Un contrôle est ouvert » quand Internet est revenu : il n'a plus rien à dire.
    /// Resté ouvert, il retiendrait aussi la mise à jour de Préau, qui attend que toutes ses fenêtres soient fermées.
    /// </summary>
    public static void CloseAfterExam(this Window notice, Func<Task<Reply>> readStatus) => notice.KeepFresh(async () =>
    {
        if ((await readStatus()).Exam is { Phase: not ExamPhase.Working })
        {
            notice.Close();
        }
    });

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
