using System.ComponentModel;
using System.Diagnostics;
using System.Security.Claims;
using System.Security.Principal;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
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
using Preau.Core.Storage;
using Preau.Windows.Host;
using Preau.Windows.Install;

namespace Preau.App;

/// <summary>Choisit les écrans à ouvrir selon la façon dont Préau est lancé.</summary>
internal sealed class AppStart(App app, IClassicDesktopStyleApplicationLifetime desktop)
{
    /// <summary>Lancé par le service dans la session de contrôle.</summary>
    public const string ExamArgument = "--controle";

    private readonly PreauPaths _paths = PreauPaths.Default;
    private PreauSettings _settings = new();

    public async void Open()
    {
        _settings = new JsonStore<PreauSettings>(_paths.Settings, PreauJsonContext.Default.PreauSettings).Read() ?? _settings;
        app.Apply(_settings.Appearance);
        switch (desktop.Args?.FirstOrDefault())
        {
            case ExamArgument:
                new ExamScreens(new ExamFlow(new ExamDesk(_paths, _settings), _settings, TimeProvider.System)).Open();
                break;
            case PreauInstaller.SetupArgument when IsElevated(PreauInstaller.SetupArgument):
                SetupFlow setup = new(new SetupMachine(_paths), CreateKit());
                Show(SheetWindow.Create("Installer Préau", setup));
                await setup.StartAsync();
                break;
            case PreauInstaller.RemoveArgument when IsElevated(PreauInstaller.RemoveArgument):
                RemovalFlow removal = new(new RemovalMachine(_paths, () => desktop.MainWindow));
                Show(SheetWindow.Create("Retirer Préau", removal));
                removal.Start();
                break;
            case PreauInstaller.ManagementArgument when IsElevated(PreauInstaller.ManagementArgument):
                OpenManagement();
                break;
            case PreauHost.NoticeArgument:
                await OpenNoticeAsync();
                break;
            case null when Environment.UserName.Equals(_settings.AccountName, StringComparison.OrdinalIgnoreCase):
                // Dans la session de contrôle, le service a déjà ouvert les bons écrans.
                desktop.Shutdown();
                break;
            case null when !IsAdministrator():
                StudentFlow student = new(CreateDesk(), _settings, TimeProvider.System, app.Apply);
                ShowOnce(PreauWindow.Create("Préau", new StudentView { DataContext = student }, 980, 566), student.RefreshAsync);
                break;
            case null when IsElevated(PreauInstaller.ManagementArgument):
                OpenManagement();
                break;
            default:
                desktop.Shutdown();
                break;
        }
    }

    private void OpenManagement()
    {
        DeskFlow flow = new(CreateDesk(), CreateKit(), _settings, TimeProvider.System, app.Apply);
        ShowOnce(PreauWindow.Create("Préau, gestion", new DeskView { DataContext = flow }, 1280, 720), flow.RefreshAsync);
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
            desktop.Shutdown();
        }
    }

    private WindowsDesk CreateDesk() => new(_paths, () => desktop.MainWindow);

    private WindowsKit CreateKit() => new(_paths, AidCatalog.LoadBuiltin().With(_settings.CustomAids), () => desktop.MainWindow);

    private void ShowOnce(Window window, Func<Task> refresh)
    {
        if (RunningWindow.BringForward(window.Title!))
        {
            desktop.Shutdown();
            return;
        }

        Show(window);
        window.KeepFresh(refresh);
    }

    private void Show(Window window)
    {
        desktop.MainWindow = window;
        window.Closed += (_, _) => desktop.Shutdown();
        window.Show();
    }

    /// <summary>
    /// La personne fait-elle partie des administrateurs, même si Préau n'a pas encore ces droits ?
    /// Windows les retire du programme jusqu'à la question « Voulez-vous autoriser cette application ? ».
    /// </summary>
    private static bool IsAdministrator()
    {
        const string administrators = "S-1-5-32-544";
        using WindowsIdentity user = WindowsIdentity.GetCurrent();
        return Environment.IsPrivilegedProcess
            || user.Claims.Any(c => c.Type is ClaimTypes.GroupSid or ClaimTypes.DenyOnlySid && c.Value == administrators);
    }

    /// <summary>Sinon, relance Préau en demandant ces droits à Windows. Répondre « Non » ferme simplement Préau.</summary>
    private static bool IsElevated(string argument)
    {
        if (Environment.IsPrivilegedProcess)
        {
            return true;
        }

        try
        {
            Process.Start(new ProcessStartInfo(Environment.ProcessPath!, argument) { UseShellExecute = true, Verb = "runas" })?.Dispose();
        }
        catch (Win32Exception)
        {
            // L'utilisateur a refusé.
        }

        return false;
    }
}
