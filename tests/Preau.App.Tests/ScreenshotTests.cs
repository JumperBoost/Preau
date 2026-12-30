using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Styling;
using Avalonia.Threading;
using Preau.App.Desk;
using Preau.App.Exam;
using Preau.App.Removal;
using Preau.App.Setup;
using Preau.App.Sheets;
using Preau.Core.Checks;
using Preau.Core.Copies;
using Preau.Core.Link;
using Preau.Core.Sessions;
using Preau.Core.Settings;

namespace Preau.App.Tests;

/// <summary>Dessine chaque écran. PREAU_IMAGES donne le dossier où garder les images.</summary>
public class ScreenshotTests
{
    private static readonly string? Folder = Environment.GetEnvironmentVariable("PREAU_IMAGES");

    [AvaloniaFact]
    public async Task Exam_screens()
    {
        FakeDesk desk = new();
        ExamFlow flow = Create(desk);
        Window window = Show(new ExamView { DataContext = flow });
        Save(window, "eleve-0-preparation");
        await flow.StartAsync();
        Save(window, "eleve-1-choix");
        flow.SelectCommand.Execute(flow.Modes[1]);
        Save(window, "eleve-1-choix-sans-correcteur");
        flow.SelectCommand.Execute(flow.Modes[2]);
        Save(window, "eleve-1-choix-maths");
        flow.SelectCommand.Execute(flow.Modes[0]);
        await flow.BeginCommand.ExecuteAsync(null);
        await flow.FinishCommand.ExecuteAsync(null);
        Save(window, "eleve-3-fin");
        desk.Key = new UsbKey("E:\\");
        await flow.RefreshAsync();
        Save(window, "eleve-3-fin-cle");
        await flow.CloseSessionCommand.ExecuteAsync(null);
        Save(window, "eleve-4-message-cle");
        await flow.DeliverCommand.ExecuteAsync(null);
        Save(window, "eleve-3-fin-verifiee");
    }

    [AvaloniaTheory]
    [InlineData(4)]
    [InlineData(6)]
    public async Task Many_modes(int count)
    {
        string[] names = ["Anglais", "Histoire-géographie", "Sciences"];
        PreauSettings settings = new()
        {
            Modes =
            [
                .. PreauSettings.DefaultModes,
                .. names.Take(count - 3).Select((n, i) => new ExamMode { Id = $"m{i}", Name = n, Description = "Un mode ajouté", Color = "#7A3E9D" }),
            ],
        };
        ExamFlow exam = new(new FakeDesk(), settings, new FakeDesk.Clock());
        Window window = Show(new ExamView { DataContext = exam });
        await exam.StartAsync();
        Save(window, $"eleve-1-choix-{count}-modes");

        SetupFlowTests.FakeKit kit = new();
        kit.Installed.Add("cartable-fantastique");
        DeskFlow desk = new(new FakePc(), kit, settings, new FakeDesk.Clock(), _ => { });
        window = Show(new DeskView { DataContext = desk });
        await desk.RefreshAsync();
        Save(window, $"gestion-0-accueil-{count}-modes");
        await desk.OpenModesCommand.ExecuteAsync(null);
        Save(window, $"gestion-2-modes-{count}");
        await desk.OpenKitCommand.ExecuteAsync(null);
        Save(window, $"gestion-3-trousse-{count}");
        await desk.OpenCopiesCommand.ExecuteAsync(null);
        CopiesPage copies = (CopiesPage)desk.Page!;
        await copies.DeliverCommand.ExecuteAsync(null);
        Save(window, $"gestion-1-copies-note-{count}");
    }

    [AvaloniaFact]
    public async Task Messages_and_label()
    {
        FakeDesk desk = new();
        desk.Status = desk.Status with { Opening = Opening.OfferPrevious, ModeId = "controle", PreviousSave = FakeDesk.Morning };
        ExamFlow flow = Create(desk);
        Window window = Show(new ExamView { DataContext = flow });
        await flow.StartAsync();
        Save(window, "eleve-4-message-reprendre");
        await flow.Message!.PrimaryCommand.ExecuteAsync(null);

        Window label = new() { Content = new LabelView { DataContext = flow }, SizeToContent = SizeToContent.WidthAndHeight, Background = Brushes.WhiteSmoke };
        label.Show();
        Save(label, "eleve-2-etiquette");
        desk.Battery = 14;
        await flow.RefreshAsync();
        Save(label, "eleve-2-etiquette-batterie");
    }

    [AvaloniaFact]
    public async Task Setup_screens()
    {
        SetupFlowTests.FakePc pc = new();
        SetupFlow flow = new(pc, new SetupFlowTests.FakeKit());
        Window window = Show(new SheetView { DataContext = flow });
        await flow.StartAsync();
        Save(window, "installation-1-windows");
        await SetupFlowTests.Press(flow, "Continuer");
        Save(window, "installation-2-compte");
        await SetupFlowTests.Press(flow, "Créer le compte");
        Save(window, "installation-3-trousse");
        await SetupFlowTests.Press(flow, "Continuer");
        Save(window, "installation-4-essai");
    }

    [AvaloniaFact]
    public async Task Removal_screens()
    {
        RemovalFlowTests.FakeMachine machine = new() { Refused = UndoStep.Software };
        RemovalFlow flow = new(machine);
        Window window = Show(new SheetView { DataContext = flow });
        flow.Start();
        Save(window, "retrait-1-question");
        await SetupFlowTests.Press(flow, "Retirer Préau");
        Save(window, "retrait-2-echec");
        machine.Refused = null;
        await SetupFlowTests.Press(flow, "Réessayer");
        Save(window, "retrait-3-fini");
    }

    [AvaloniaTheory]
    [InlineData("")]
    [InlineData("-sombre")]
    public async Task Management_screens(string suffix)
    {
        FakePc pc = new();
        DeskFlow flow = new(pc, new SetupFlowTests.FakeKit(), new PreauSettings(), new FakeDesk.Clock(), _ => { });
        Window window = Show(new DeskView { DataContext = flow });
        window.RequestedThemeVariant = suffix.Length == 0 ? ThemeVariant.Light : ThemeVariant.Dark;
        await flow.RefreshAsync();
        Save(window, "gestion-0-accueil" + suffix);
        await flow.OpenCopiesCommand.ExecuteAsync(null);
        Save(window, "gestion-1-copies" + suffix);
        await flow.OpenModesCommand.ExecuteAsync(null);
        Save(window, "gestion-2-modes" + suffix);
        ((ModesPage)flow.Page!).AddCommand.Execute(null);
        Save(window, "gestion-2-modes-ajout" + suffix);
        await flow.OpenKitCommand.ExecuteAsync(null);
        Save(window, "gestion-3-trousse" + suffix);
        await flow.OpenSettingsCommand.ExecuteAsync(null);
        Save(window, "gestion-5-reglages" + suffix);
        await flow.OpenInternetCommand.ExecuteAsync(null);
        Save(window, "gestion-6-internet" + suffix);
        await flow.OpenVersionCommand.ExecuteAsync(null);
        Save(window, "gestion-7-version" + suffix);
        pc.Reply = pc.Reply with { Report = FakePc.Report(new CheckItem("loupe", "Loupe", CheckState.Blocked)) };
        await flow.GoHomeCommand.ExecuteAsync(null);
        Save(window, "gestion-0-accueil-alerte" + suffix);
        await flow.OpenSoftwareCommand.ExecuteAsync(null);
        Save(window, "gestion-4-logiciels" + suffix);
    }

    [AvaloniaFact]
    public async Task Student_screens()
    {
        FakePc pc = new();
        StudentFlow flow = new(pc, new PreauSettings(), new FakeDesk.Clock(), _ => { });
        Window window = new() { Content = new StudentView { DataContext = flow }, Width = 980, Height = 566 };
        window.Show();
        await flow.RefreshAsync();
        Save(window, "acces-1-accueil");
        flow.LeaveCommand.Execute(null);
        Save(window, "acces-2-passage");
        flow.GoBackCommand.Execute(null);
        flow.OpenLookCommand.Execute(null);
        Save(window, "acces-3-police");
    }

    private static ExamFlow Create(FakeDesk desk) => new(desk, new PreauSettings(), new FakeDesk.Clock());

    private static Window Show(Control content)
    {
        Window window = new() { Content = content, Width = 1280, Height = 720 };
        window.Show();
        return window;
    }

    private static void Save(Window window, string name)
    {
        Dispatcher.UIThread.RunJobs();
        AvaloniaHeadlessPlatform.ForceRenderTimerTick();
        Bitmap? frame = window.CaptureRenderedFrame();
        Assert.NotNull(frame);
        if (Folder is not null)
        {
            Directory.CreateDirectory(Folder);
            using FileStream file = File.Create(Path.Combine(Folder, name + ".png"));
            frame.Save(file, new PngBitmapEncoderOptions());
        }
    }
}
