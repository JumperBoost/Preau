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
    private const int TabsHeight = 54;

    private readonly PreauPaths _paths = PreauPaths.Default;

    /// <summary>Tenu tant que l'avis est ouvert : dans la même session, un deuxième ne se pose pas par-dessus.</summary>
    private static Mutex? _notice;

    public async void Open(PreauScreen screen)
    {
        app.Apply(settings.Appearance);
        switch (screen)
        {
            case PreauScreen.Exam:
                new ExamScreens(new ExamFlow(new ExamDesk(_paths), settings, TimeProvider.System, app.Apply)).Open();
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
                OpenStudent();
                break;
            default:
                OpenManagement();
                break;
        }
    }

    private void OpenStudent()
    {
        bool isAdministrator = ScreenChoice.IsAdministrator();
        WindowsDesk desk = CreateDesk();
        StudentFlow student = new(desk, ScreenChoice.AccountSid, TimeProvider.System, app.Apply) { ShowsManagement = !isAdministrator };
        MainFlow flow = new(desk, student, management: null, hasTabs: isAdministrator);
        Window window = PreauWindow.Create(ScreenChoice.StudentTitle, new MainView { DataContext = flow }, 980, isAdministrator ? 566 + TabsHeight : 566);
        flow.Replaced += (_, _) => window.Close();
        Show(window, flow.RefreshAsync);
    }

    private void OpenManagement()
    {
        WindowsDesk desk = CreateDesk();
        DeskFlow management = new(desk, CreateKit(), settings, TimeProvider.System, app.Apply);
        StudentFlow student = new(desk, accountSid: null, TimeProvider.System, applyAppearance: null) { ShowsManagement = false };
        MainFlow flow = new(desk, student, management, hasTabs: true);
        Show(PreauWindow.Create(ScreenChoice.ManagementTitle, new MainView { DataContext = flow }, 1280, 720 + TabsHeight), flow.RefreshAsync);
    }

    private async Task OpenNoticeAsync()
    {
        WindowsDesk desk = CreateDesk();
        if (settings.FindStudentOf(ScreenChoice.AccountSid) is { } student && desk.LoadPreferences(student.Id).Appearance is { } own)
        {
            app.Apply(own);
        }

        Reply status = await desk.SendAsync(new Request { Kind = RequestKind.Status });
        bool isExamOpen = status.Exam is { Phase: ExamPhase.Working };
        ProblemNotice? notice = isExamOpen ? ProblemNotice.ExamOpen : status.Report is { } report ? ProblemNotice.From(report) : null;
        _notice = new Mutex(initiallyOwned: false, isExamOpen ? @"Local\Preau.Avis.Controle" : @"Local\Preau.Avis.Probleme", out bool isFirst);
        if (notice is null || !isFirst)
        {
            // Si le service a répondu tout de suite, Avalonia n'a pas fini de démarrer et ne supporterait pas d'être arrêté.
            Dispatcher.UIThread.Post(() => desktop.Shutdown());
            return;
        }

        Window window = PreauWindow.CreateNotice(notice, () => desk.StartManagement());
        Show(window);
        if (isExamOpen)
        {
            window.KeepFresh(CloseWhenOverAsync); // Internet est revenu : l'avis n'a plus rien à dire.
        }

        async Task CloseWhenOverAsync()
        {
            if ((await desk.SendAsync(new Request { Kind = RequestKind.Status })).Exam is { Phase: not ExamPhase.Working })
            {
                window.Close();
            }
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
