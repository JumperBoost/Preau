using System.ComponentModel;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Platform;
using Avalonia.Threading;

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
        Content = new LabelView { DataContext = flow },
        SizeToContent = SizeToContent.WidthAndHeight,
        WindowDecorations = WindowDecorations.None,
        CanResize = false,
        Topmost = true,
        ShowInTaskbar = false,
        ShowActivated = false,
        Background = Brushes.Transparent,
        TransparencyLevelHint = [WindowTransparencyLevel.Transparent],
    };

    public void Open()
    {
        // Rien ne ferme ces fenêtres au clavier : c'est « Fermer la session » qui termine le contrôle.
        _main.Closing += KeepOpen;
        _label.Closing += KeepOpen;
        _label.SizeChanged += (_, _) => PlaceLabel();
        flow.PropertyChanged += OnFlowChanged;
        _main.Show();
        DispatcherTimer timer = new() { Interval = TimeSpan.FromSeconds(2) };
        timer.Tick += async (_, _) => await flow.RefreshAsync();
        timer.Start();
        _ = flow.StartAsync();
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

    /// <summary>En haut, au milieu : sur la barre de titre de LibreOffice, sans cacher ses boutons.</summary>
    private void PlaceLabel()
    {
        if (_label.Screens.Primary is { } screen)
        {
            int width = (int)(_label.Bounds.Width * screen.Scaling);
            _label.Position = new PixelPoint(screen.WorkingArea.X + ((screen.WorkingArea.Width - width) / 2), screen.WorkingArea.Y);
        }
    }
}
