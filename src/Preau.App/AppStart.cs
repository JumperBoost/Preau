using System.ComponentModel;
using System.Diagnostics;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Preau.App.Exam;
using Preau.App.Kit;
using Preau.App.Removal;
using Preau.App.Setup;
using Preau.App.Sheets;
using Preau.Core;
using Preau.Core.Aids;
using Preau.Core.Settings;
using Preau.Core.Storage;
using Preau.Windows.Install;

namespace Preau.App;

/// <summary>Choisit les écrans à ouvrir selon la façon dont Préau est lancé.</summary>
internal static class AppStart
{
    /// <summary>Lancé par le service dans la session de contrôle.</summary>
    public const string ExamArgument = "--controle";

    public static void Open(App app, IClassicDesktopStyleApplicationLifetime desktop)
    {
        PreauPaths paths = PreauPaths.Default;
        PreauSettings settings = new JsonStore<PreauSettings>(paths.Settings, PreauJsonContext.Default.PreauSettings).Read() ?? new PreauSettings();
        app.Apply(settings.Appearance);
        switch (desktop.Args?.FirstOrDefault())
        {
            case ExamArgument:
                new ExamScreens(new ExamFlow(new ExamDesk(paths, settings), settings, TimeProvider.System)).Open();
                break;
            case PreauInstaller.SetupArgument when IsAdministrator(desktop):
                SetupFlow setup = new(new SetupMachine(paths), new WindowsKit(paths, AidCatalog.LoadBuiltin().With(settings.CustomAids), () => desktop.MainWindow));
                Show(desktop, "Installer Préau", setup);
                _ = setup.StartAsync();
                break;
            case PreauInstaller.RemoveArgument when IsAdministrator(desktop):
                RemovalFlow removal = new(new RemovalMachine(paths, () => desktop.MainWindow));
                Show(desktop, "Retirer Préau", removal);
                removal.Start();
                break;
            default:
                desktop.Shutdown();
                break;
        }
    }

    private static void Show(IClassicDesktopStyleApplicationLifetime desktop, string title, SheetFlow flow)
    {
        Window window = SheetWindow.Create(title, flow);
        desktop.MainWindow = window;
        window.Closed += (_, _) => desktop.Shutdown();
        window.Show();
    }

    /// <summary>Sinon, relance Préau en demandant ces droits à Windows. Répondre « Non » ferme simplement Préau.</summary>
    private static bool IsAdministrator(IClassicDesktopStyleApplicationLifetime desktop)
    {
        if (Environment.IsPrivilegedProcess)
        {
            return true;
        }

        try
        {
            Process.Start(new ProcessStartInfo(Environment.ProcessPath!, desktop.Args!) { UseShellExecute = true, Verb = "runas" })?.Dispose();
        }
        catch (Win32Exception)
        {
            // L'utilisateur a refusé.
        }

        return false;
    }
}
