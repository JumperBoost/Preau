using Avalonia.Controls.ApplicationLifetimes;
using Preau.App.Exam;
using Preau.Core;
using Preau.Core.Settings;
using Preau.Core.Storage;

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
        if (desktop.Args?.Contains(ExamArgument) == true)
        {
            new ExamScreens(new ExamFlow(new ExamDesk(paths, settings), settings, TimeProvider.System)).Open();
            return;
        }

        desktop.Shutdown();
    }
}
