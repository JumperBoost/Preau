using Avalonia;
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

    private readonly SortedSet<string> _problems = [];
    private string _look = "";
    private Size? _size;

    /// <summary>Un texte plus large ou plus espacé ne doit rien rendre illisible de plus.</summary>
    [AvaloniaTheory]
    [InlineData(FontChoice.Luciole, true)]
    [InlineData(FontChoice.OpenDyslexic, false)]
    [InlineData(FontChoice.OpenDyslexic, true)]
    public async Task Texts_stay_readable_with_every_font(FontChoice font, bool isSpaced)
    {
        App app = (App)Application.Current!;
        await DrawAllAsync();
        string[] before = [.. _problems];
        _problems.Clear();
        _look = $"-{font}{(isSpaced ? "-espacé" : "")}";
        app.Apply(new Appearance { Font = font, SpacedText = isSpaced });
        try
        {
            await DrawAllAsync();
        }
        finally
        {
            app.Apply(new Appearance());
        }

        string[] added = [.. _problems.Except(before)];
        Assert.True(added.Length == 0, string.Join(Environment.NewLine, added));
    }

    /// <summary>Une fenêtre ordinaire se redimensionne : rien ne doit y devenir illisible.</summary>
    [AvaloniaTheory]
    [InlineData(1920, 1040)]
    [InlineData(1366, 700)]
    [InlineData(1100, 580)]
    [InlineData(1030, 1150)]
    [InlineData(760, 720)]
    [InlineData(1280, 460)]
    [InlineData(760, 460)]
    public async Task Ordinary_windows_can_be_resized(double width, double height)
    {
        _size = new Size(width, height);
        _look = $"-{width}x{height}";
        await Many_modes(4);
        await Setup_screens();
        await Removal_screens();
        await Management_screens("");
        await Student_screens();
        Assert.True(_problems.Count == 0, string.Join(Environment.NewLine, _problems));
    }

    /// <summary>La plus petite fenêtre possible, avec les textes les plus larges : tout doit encore s'atteindre.</summary>
    [AvaloniaTheory]
    [InlineData(FontChoice.Luciole)]
    [InlineData(FontChoice.OpenDyslexic)]
    public async Task The_smallest_window_works_with_spaced_text(FontChoice font)
    {
        App app = (App)Application.Current!;
        app.Apply(new Appearance { Font = font, SpacedText = true });
        try
        {
            await Ordinary_windows_can_be_resized(760, 460);
        }
        finally
        {
            app.Apply(new Appearance());
        }
    }

    private async Task DrawAllAsync()
    {
        await Exam_screens();
        await Many_modes(4);
        await Messages_and_label();
        await Setup_screens();
        await Removal_screens();
        await Management_screens("");
        await Student_screens();
    }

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
        desk.Keys = [FakeDesk.Teacher, FakeDesk.Other];
        await flow.RefreshAsync();
        Save(window, "eleve-3-fin-deux-cles");
        desk.Keys = [FakeDesk.Teacher];
        await flow.RefreshAsync();
        Save(window, "eleve-3-fin-cle");
        await flow.CloseSessionCommand.ExecuteAsync(null);
        Save(window, "eleve-4-message-cle");
        await flow.DeliverCommand.ExecuteAsync(FakeDesk.Teacher);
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
        HealthReport missing = FakePc.Report(
            new CheckItem("grammalecte", "Grammalecte", CheckState.Missing) { AidId = "grammalecte" },
            new CheckItem("lirecouleur", "LireCouleur", CheckState.Missing) { AidId = "lirecouleur" },
            new CheckItem("cartable-fantastique", "Cartable Fantastique", CheckState.Missing) { AidId = "cartable-fantastique" });
        ExamFlow exam = new(new FakeDesk { Report = missing }, settings, new FakeDesk.Clock());
        Window window = Show(new ExamView { DataContext = exam });
        await exam.StartAsync();
        Save(window, $"eleve-1-choix-{count}-modes");

        SetupFlowTests.FakeKit kit = new();
        kit.Installed.Add("cartable-fantastique");
        DeskFlow desk = new(new FakePc(), kit, settings, new FakeDesk.Clock(), _ => { });
        window = Show(new DeskView { DataContext = desk });
        await desk.RefreshAsync();
        Save(window, $"gestion-0-accueil-{count}-modes");
        FakePc first = new();
        first.Copies.Clear();
        first.Reply = first.Reply with { Report = missing };
        DeskFlow empty = new(first, kit, settings, new FakeDesk.Clock(), _ => { });
        Window firstDay = Show(new DeskView { DataContext = empty });
        await empty.RefreshAsync();
        Save(firstDay, $"gestion-0-accueil-premier-jour-{count}");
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
        desk.Unsaved = "Réponses de géographie.txt – Bloc-notes";
        await flow.FinishCommand.ExecuteAsync(null);
        Save(window, "eleve-4-message-pas-enregistre");
        desk.Unsaved = null;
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
        await SetupFlowTests.Press(flow, "Continuer");
        Save(window, "installation-3-trousse");
        await SetupFlowTests.Press(flow, "Continuer");
        Save(window, "installation-4-recapitulatif");
        await SetupFlowTests.Press(flow, "Installer");
        Save(window, "installation-5-fini");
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
        ModesPage modes = (ModesPage)flow.Page!;
        modes.EditCommand.Execute(modes.Columns[0]);
        Save(window, "gestion-2-modes-changer" + suffix);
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
        Window window = Show(new StudentView { DataContext = flow }, 980, 566);
        await flow.RefreshAsync();
        Save(window, "acces-1-accueil");
        flow.LeaveCommand.Execute(null);
        Save(window, "acces-2-passage");
        flow.GoBackCommand.Execute(null);
        flow.OpenLookCommand.Execute(null);
        Save(window, "acces-3-police");
    }

    private static ExamFlow Create(FakeDesk desk) => new(desk, new PreauSettings(), new FakeDesk.Clock());

    private Window Show(Control content, double width = 1280, double height = 720)
    {
        Window window = new() { Content = content, Width = _size?.Width ?? width, Height = _size?.Height ?? height };
        window.Show();
        return window;
    }

    private void Save(Window window, string name)
    {
        Dispatcher.UIThread.RunJobs();
        AvaloniaHeadlessPlatform.ForceRenderTimerTick();
        _problems.UnionWith(TextFit.FindProblems(window)
            .Where(p => !name.Contains("message", StringComparison.Ordinal) || !p.StartsWith("superposés", StringComparison.Ordinal)) // Le message est posé sur la feuille.
            .Select(p => $"{name}, {p}"));
        name += _look;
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
