using System.ComponentModel;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform;
using Avalonia.Threading;
using Preau.Windows.Sessions;

namespace Preau.App.Exam;

/// <summary>Les deux fenêtres du contrôle : le grand écran, et l'étiquette posée sur LibreOffice.</summary>
internal sealed class ExamScreens(ExamFlow flow)
{
    private readonly Window _main = new()
    {
        Title = "Préau",
        Content = new ExamView { DataContext = flow },
        WindowState = WindowState.FullScreen,
        WindowDecorations = WindowDecorations.None,
        Topmost = true,
        ShowInTaskbar = false,
    };

    private readonly Window _label = new()
    {
        Title = "Préau, contrôle en cours",
        Content = new LabelView { DataContext = flow, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top },
        SizeToContent = SizeToContent.WidthAndHeight,
        WindowDecorations = WindowDecorations.None,
        CanResize = false,
        Topmost = true,
        ShowInTaskbar = false,
        ShowActivated = false,
        Background = Brushes.Transparent,
        TransparencyLevelHint = [WindowTransparencyLevel.Transparent],
    };

    private readonly DispatcherTimer _clock = new();
    private int _labelHeight;

    public void Open()
    {
        // Rien ne ferme ces fenêtres au clavier : c'est « Fermer la session » qui termine le contrôle.
        _main.Closing += KeepOpen;
        _label.Closing += KeepOpen;
        _label.SizeChanged += (_, _) => PlaceLabel();
        _label.ScalingChanged += (_, _) => PlaceLabel();
        _main.Screens.Changed += (_, _) => FitScreen();
        flow.PropertyChanged += OnFlowChanged;
        _main.Show();
        Repeat(TimeSpan.FromSeconds(2), flow.RefreshAsync);
        Repeat(TimeSpan.FromSeconds(0.5), WatchAsync);
        _clock.Tick += (_, _) => TickClock();
        flow.Label.Clock.PropertyChanged += OnClockChanged;
        _ = flow.StartAsync();
    }

    /// <summary>Un passage qui dure n'en lance pas un deuxième par-dessus.</summary>
    private static void Repeat(TimeSpan interval, Func<Task> action)
    {
        DispatcherTimer timer = new() { Interval = interval };
        timer.Tick += async (_, _) =>
        {
            timer.Stop();
            await action();
            timer.Start();
        };
        timer.Start();
    }

    /// <summary>Chaque seconde ou chaque minute, selon ce qui est affiché : jamais pour rien.</summary>
    private void TickClock()
    {
        _clock.Stop();
        if (flow.Page == ExamPage.Working && flow.Label.Clock.IsShown)
        {
            const int margin = 15; // Un minuteur peut sonner un peu en avance.
            _clock.Interval = flow.UpdateClock() + TimeSpan.FromMilliseconds(margin);
            _clock.Start();
        }
    }

    /// <summary>« Annuler » disparaît avant la minute suivante.</summary>
    private void OnClockChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(ClockState.CanUndo) && flow.Label.Clock.CanUndo)
        {
            Dispatcher.UIThread.Post(TickClock);
        }
    }

    private static void KeepOpen(object? sender, WindowClosingEventArgs e) =>
        e.Cancel = e.CloseReason is not (WindowCloseReason.OSShutdown or WindowCloseReason.ApplicationShutdown);

    private void OnFlowChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is not (nameof(ExamFlow.Page) or nameof(ExamFlow.Message)))
        {
            return;
        }

        bool working = flow.Page == ExamPage.Working;
        if (working)
        {
            _label.Show();
            PlaceLabel();
            TickClock();
        }
        else
        {
            _label.Hide();
        }

        if (working && flow.Message is null)
        {
            _main.Hide();
        }
        else
        {
            _main.Show();
            _main.WindowState = WindowState.FullScreen;
            _main.Activate();
        }
    }

    private Task WatchAsync()
    {
        PlaceLabel(); // Windows peut déplacer l'étiquette après avoir annoncé le changement d'écran.
        return flow.WatchExplorerAsync();
    }

    /// <summary>Après un changement de résolution, le grand écran garderait l'ancienne taille.</summary>
    private void FitScreen()
    {
        if (_main.IsVisible)
        {
            _main.WindowState = WindowState.Normal;
            _main.WindowState = WindowState.FullScreen;
        }

        PlaceLabel();
    }

    /// <summary>En haut, au milieu : sur la barre de titre de LibreOffice, sans cacher ses boutons.</summary>
    private void PlaceLabel()
    {
        if (!_label.IsVisible || _label.Screens.Primary is not { } screen || _label.Content is not LabelView view)
        {
            return;
        }

        PixelRect room = screen.WorkingArea;
        int usual = (int)(view.UsualWidth * screen.Scaling);
        int width = (int)(view.Bounds.Width * screen.Scaling);
        int left = Math.Clamp(room.X + ((room.Width - usual) / 2), room.X, Math.Max(room.X, room.Right - width));
        PixelPoint place = new(left, room.Y);
        if (_label.Position != place)
        {
            _label.Position = place;
        }

        int height = (int)Math.Ceiling(view.Bounds.Height * screen.Scaling);
        if (height > 0 && height != _labelHeight && _label.TryGetPlatformHandle() is { } window)
        {
            _labelHeight = height;
            WindowShape.KeepTop(window.Handle, height); // Les menus de LibreOffice sont juste dessous.
        }
    }
}
