using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Threading;
using Preau.App.Desk;
using Preau.App.Exam;
using Preau.App.Kit;
using Preau.App.Removal;
using Preau.App.Setup;
using Preau.App.Sheets;
using Preau.Core;
using Preau.Core.Aids;
using Preau.Core.Checks;
using Preau.Core.Link;
using Preau.Core.Sessions;
using Preau.Core.Settings;
using Preau.Windows.Host;

namespace Preau.App;

/// <summary>Ouvre l'écran choisi, avec tout ce dont il a besoin.</summary>
internal sealed class AppStart(App app, IClassicDesktopStyleApplicationLifetime desktop, PreauSettings settings)
{
    private readonly PreauPaths _paths = PreauPaths.Default;

    public async void Open(PreauScreen screen)
    {
        app.Apply(settings.Appearance);
        switch (screen)
        {
            case PreauScreen.Exam:
                new ExamScreens(new ExamFlow(new ExamDesk(_paths, settings), settings, TimeProvider.System)).Open();
                break;
            case PreauScreen.Setup:
                SetupFlow setup = new(new SetupMachine(_paths), CreateKit());
                Show(SheetWindow.Create(ScreenChoice.SetupTitle, setup));
                await setup.StartAsync();
                break;
            case PreauScreen.Removal:
                RemovalFlow removal = new(new RemovalMachine(_paths, () => desktop.MainWindow));
                Show(SheetWindow.Create("Retirer Préau", removal));
                removal.Start();
                break;
            case PreauScreen.Notice:
                await OpenNoticeAsync();
                break;
            case PreauScreen.Student:
                StudentFlow student = new(CreateDesk(), settings, TimeProvider.System, app.Apply);
                Show(PreauWindow.Create(ScreenChoice.StudentTitle, new StudentView { DataContext = student }, 980, 566), student.RefreshAsync);
                break;
            default:
                DeskFlow management = new(CreateDesk(), CreateKit(), settings, TimeProvider.System, app.Apply);
                Show(PreauWindow.Create(ScreenChoice.ManagementTitle, new DeskView { DataContext = management }, 1280, 720), management.RefreshAsync);
                break;
        }
    }

    private async Task OpenNoticeAsync()
    {
        WindowsDesk desk = CreateDesk();
        Reply status = await desk.SendAsync(new Request { Kind = RequestKind.Status });
        ProblemNotice? found = status.Exam is { Phase: ExamPhase.Working } ? ProblemNotice.ExamOpen
            : status.Report is { } report ? ProblemNotice.From(report) : null;
        if (found is { } notice)
        {
            Show(PreauWindow.CreateNotice(notice, desk.StartManagement));
        }
        else
        {
            // Si le service a répondu tout de suite, Avalonia n'a pas fini de démarrer et ne supporterait pas d'être arrêté.
            Dispatcher.UIThread.Post(() => desktop.Shutdown());
        }
    }

    private WindowsDesk CreateDesk() => new(_paths, () => desktop.MainWindow);

    private WindowsKit CreateKit() => new(_paths, AidCatalog.LoadBuiltin().With(settings.CustomAids), () => desktop.MainWindow);

    private void Show(Window window, Func<Task> refresh)
    {
        Show(window);
        window.KeepFresh(refresh);
    }

    private void Show(Window window)
    {
        desktop.MainWindow = window;
        window.Closed += (_, _) => desktop.Shutdown();
        window.Show();
    }
}
