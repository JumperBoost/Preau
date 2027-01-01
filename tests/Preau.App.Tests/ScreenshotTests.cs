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
        await Student_screens("");
        await Who_takes_the_exam(6);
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
        await Student_screens("");
        await Who_takes_the_exam(6);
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
        ExamFlow exam = new(new FakeDesk { Report = missing }, settings, new FakeDesk.Clock(), _ => { });
        Window window = Show(new ExamView { DataContext = exam });
        await exam.StartAsync();
        Save(window, $"eleve-1-choix-{count}-modes");

        SetupFlowTests.FakeKit kit = new();
        kit.Installed.Add("cartable-fantastique");
        DeskFlow desk = new(new FakePc(), kit, settings, new FakeDesk.Clock());
        window = Show(CreateMain(new FakePc(), desk), 1280, 774);
        await desk.RefreshAsync();
        Save(window, $"gestion-0-accueil-{count}-modes");
        FakePc first = new();
        first.Copies.Clear();
        first.Reply = first.Reply with { Report = missing };
        DeskFlow empty = new(first, kit, settings, new FakeDesk.Clock());
        Window firstDay = Show(CreateMain(first, empty), 1280, 774);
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
        desk.Status = desk.Status with { Openings = [new StudentOpening(Student.FirstId, Opening.OfferPrevious, "controle", FakeDesk.Morning)] };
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
        flow.Label.Ready(null);
        Save(label, "eleve-2-etiquette-debut");
        await flow.RefreshAsync();
        Save(label, "eleve-2-etiquette");
        desk.Battery = 14;
        await flow.RefreshAsync();
        Save(label, "eleve-2-etiquette-batterie");
        desk.Battery = null;
        await flow.RefreshAsync();
        await flow.ResetClockCommand.ExecuteAsync(null);
        Save(label, "eleve-2-etiquette-remise-a-zero");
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
        FakePc pc = CreatePcForTwo();
        UseLongDates(pc);
        DeskFlow flow = new(pc, new SetupFlowTests.FakeKit(), pc.Settings, new FakeDesk.Clock());
        MainView main = CreateMain(pc, flow);
        Window window = Show(main, 1280, 774);
        window.RequestedThemeVariant = suffix.Length == 0 ? ThemeVariant.Light : ThemeVariant.Dark;
        await flow.RefreshAsync();
        Save(window, "gestion-0-accueil" + suffix);
        await flow.OpenCopiesCommand.ExecuteAsync(null);
        CopiesPage copies = (CopiesPage)flow.Page!;
        Save(window, "gestion-1-copies" + suffix);
        copies.AskDeleteCommand.Execute(null);
        Save(window, "gestion-1-copies-supprimer" + suffix);
        await copies.DeleteCommand.ExecuteAsync(null);
        await copies.ShowTrashCommand.ExecuteAsync(null);
        Save(window, "gestion-1-copies-corbeille" + suffix);
        copies.AskDeleteCommand.Execute(null);
        Save(window, "gestion-1-copies-corbeille-supprimer" + suffix);
        await flow.OpenStudentsCommand.ExecuteAsync(null);
        StudentsPage students = (StudentsPage)flow.Page!;
        Save(window, "gestion-8-eleves" + suffix);
        await students.OpenLookCommand.ExecuteAsync(students.Students[1]);
        Save(window, "gestion-8-eleves-preferences" + suffix);
        await flow.OpenStudentsCommand.ExecuteAsync(null);
        students.RemoveCommand.Execute(students.Students[1]);
        Save(window, "gestion-8-eleves-retire" + suffix);
        await flow.OpenModesCommand.ExecuteAsync(null);
        Save(window, "gestion-2-modes" + suffix);
        ((ModesPage)flow.Page!).AddCommand.Execute(null);
        Save(window, "gestion-2-modes-ajout" + suffix);
        ModesPage modes = (ModesPage)flow.Page!;
        modes.EditCommand.Execute(modes.Columns[0]);
        Save(window, "gestion-2-modes-changer" + suffix);
        await flow.OpenKitCommand.ExecuteAsync(null);
        Save(window, "gestion-3-trousse" + suffix);
        KitPage kit = (KitPage)flow.Page!;
        kit.AddCommand.Execute(null);
        Save(window, "gestion-3-trousse-ajout" + suffix);
        await kit.AddFolderCommand.ExecuteAsync(null);
        Save(window, "gestion-3-trousse-dossier" + suffix);
        await kit.SaveCommand.ExecuteAsync(null);
        Save(window, "gestion-3-trousse-ajoutee" + suffix);
        await flow.OpenSettingsCommand.ExecuteAsync(null);
        Save(window, "gestion-5-reglages" + suffix);
        ((SettingsPage)flow.Page!).AskPasswordCommand.Execute(null);
        Save(window, "gestion-5-reglages-mot-de-passe" + suffix);
        await flow.OpenInternetCommand.ExecuteAsync(null);
        Save(window, "gestion-6-internet" + suffix);
        await flow.OpenVersionCommand.ExecuteAsync(null);
        Save(window, "gestion-7-version" + suffix);
        pc.Reply = pc.Reply with { Report = FakePc.Report(new CheckItem("loupe", "Loupe", CheckState.Blocked)) };
        await flow.GoHomeCommand.ExecuteAsync(null);
        Save(window, "gestion-0-accueil-alerte" + suffix);
        await flow.OpenSoftwareCommand.ExecuteAsync(null);
        Save(window, "gestion-4-logiciels" + suffix);
        await ((MainFlow)main.DataContext!).ShowStudentCommand.ExecuteAsync(null);
        Save(window, "gestion-9-eleve" + suffix);
    }

    [AvaloniaTheory]
    [InlineData("")]
    [InlineData("-sombre")]
    public async Task Student_screens(string suffix)
    {
        FakePc pc = new();
        UseLongDates(pc);
        StudentFlow flow = new(pc, FakePc.Account, new FakeDesk.Clock());
        Window window = Show(CreateMain(pc, flow), 980, 620);
        window.RequestedThemeVariant = suffix.Length == 0 ? ThemeVariant.Light : ThemeVariant.Dark;
        await flow.RefreshAsync();
        Save(window, "acces-1-accueil" + suffix);
        await flow.LeaveCommand.ExecuteAsync(null);
        Save(window, "acces-2-passage" + suffix);
        await flow.OpenLookCommand.ExecuteAsync(null);
        Save(window, "acces-3-preferences" + suffix);
        await flow.OpenCopiesCommand.ExecuteAsync(null);
        Save(window, "acces-4-copies" + suffix);
        CopiesPage copies = (CopiesPage)flow.Page!;
        await copies.DeleteCommand.ExecuteAsync(null);
        await copies.ShowTrashCommand.ExecuteAsync(null);
        Save(window, "acces-4-corbeille" + suffix);
        await flow.GoHomeCommand.ExecuteAsync(null);
        Save(window, "acces-1-accueil-corbeille" + suffix);

        StudentFlow unknown = new(pc, "S-1-5-21-9", new FakeDesk.Clock());
        window = Show(CreateMain(pc, unknown), 980, 620);
        await unknown.RefreshAsync();
        Save(window, "acces-5-compte-sans-eleve" + suffix);
    }

    [AvaloniaTheory]
    [InlineData(2)]
    [InlineData(6)]
    public async Task Who_takes_the_exam(int count)
    {
        string[] names = ["Camille", "Alix", "Sacha", "Charlie", "Dominique", "Maxence"];
        PreauSettings settings = new() { Students = [.. names.Take(count).Select((n, i) => new Student { Id = $"eleve-{i + 1}", Name = n })] };
        FakeDesk desk = new();
        desk.Status = desk.Status with { Openings = [new StudentOpening("eleve-2", Opening.ContinueAfterFailure, "maths", FakeDesk.Morning)] };
        ExamFlow flow = new(desk, settings, new FakeDesk.Clock(), _ => { });
        Window window = Show(new ExamView { DataContext = flow });
        await flow.StartAsync();
        Save(window, $"eleve-0-qui-{count}");
        flow.SelectStudentCommand.Execute(flow.Students[0]);
        flow.ContinueAsStudentCommand.Execute(null);
        Save(window, $"eleve-1-choix-parmi-{count}");
    }

    private static FakePc CreatePcForTwo()
    {
        FakePc pc = new() { Folder = "%ProgramFiles%/Outil" };
        pc.Settings = pc.Settings with { Students = [.. pc.Settings.Students, new Student { Id = "eleve-2", Name = "Alix" }] };
        pc.Copies.Insert(1, FakePc.Copy(new DateTime(2026, 12, 21, 8, 5, 0, DateTimeKind.Local), "Maths", isOnKey: false, "eleve-2"));
        StoredCopy subject = FakePc.Copy(new DateTime(2026, 12, 17, 13, 30, 0, DateTimeKind.Local), "Contrôle", isOnKey: false);
        pc.Trash.Add(subject with { Record = subject.Record with { IsUnanswered = true, Deleted = subject.Record.Start } });
        pc.Programs.AddRange(["outil.exe", "outil-Assistant.exe", "outil-Creator.exe", "outil-DocTool.exe", "outil-Launcher.exe", "outil-Ocr.exe", "outil-Reader.exe", "outil-Toolbox.exe"]);
        return pc;
    }

    /// <summary>« Vendredi 1er » et « Mercredi 30 septembre » : les dates les plus larges.</summary>
    private static void UseLongDates(FakePc pc)
    {
        pc.Copies[0] = FakePc.Copy(new DateTime(2027, 1, 1, 14, 10, 0, DateTimeKind.Local), "Contrôle", isOnKey: false);
        pc.Copies[^1] = FakePc.Copy(new DateTime(2026, 9, 30, 10, 20, 0, DateTimeKind.Local), "Contrôle", isOnKey: true, pc.Copies[^1].StudentId);
    }

    private static MainView CreateMain(FakePc pc, StudentFlow student) =>
        new() { DataContext = new MainFlow(pc, student, management: null, isAdministrator: false, _ => { }) };

    /// <summary>Gestion, ouverte par un administrateur qui est aussi un élève.</summary>
    private static MainView CreateMain(FakePc pc, DeskFlow management) => new()
    {
        DataContext = new MainFlow(pc, new StudentFlow(pc, FakePc.Account, new FakeDesk.Clock()) { ShowsManagement = false }, management, isAdministrator: true, _ => { }),
    };

    private static ExamFlow Create(FakeDesk desk) => new(desk, new PreauSettings(), new FakeDesk.Clock(), _ => { });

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
