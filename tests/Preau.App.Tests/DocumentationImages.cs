using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Preau.App.Desk;
using Preau.App.Exam;
using Preau.App.Setup;
using Preau.App.Sheets;
using Preau.Core.Settings;
using Preau.Core.Updates;

namespace Preau.App.Tests;

/// <summary>
/// Refait les images du README et de docs, avec des données inventées. À relancer quand un écran change :
/// PREAU_DOCUMENTATION=docs/images dotnet test tests/Preau.App.Tests --filter DocumentationImages
/// </summary>
public class DocumentationImages
{
    private static readonly string? Folder = Environment.GetEnvironmentVariable("PREAU_DOCUMENTATION");

    [AvaloniaFact]
    public async Task Exam()
    {
        FakeDesk desk = new() { Keys = [FakeDesk.Teacher] };
        ExamFlow flow = new(desk, new PreauSettings(), new FakeDesk.Clock(), _ => { });
        Window window = Show(new ExamView { DataContext = flow });
        await flow.StartAsync();
        Save(window, "choix");
        await flow.BeginCommand.ExecuteAsync(null);
        await flow.FinishCommand.ExecuteAsync(null);
        await flow.DeliverCommand.ExecuteAsync(FakeDesk.Teacher);
        Save(window, "fin");
    }

    [AvaloniaFact]
    public async Task Pupil()
    {
        FakePc pc = new();
        StudentFlow flow = new(pc, FakePc.Account, new FakeDesk.Clock());
        Window window = Show(new MainView { DataContext = new MainFlow(pc, flow, management: null, isAdministrator: false, _ => { }) }, 774);
        await flow.RefreshAsync();
        Save(window, "eleve");
    }

    [AvaloniaFact]
    public async Task Management()
    {
        SetupFlowTests.FakeKit kit = new();
        kit.Installed.AddRange(["libreoffice", "lirecouleur", "cartable-fantastique"]);
        FakePc pc = new();
        pc.Reply = pc.Reply with { Update = new UpdateStatus { Checked = FakeDesk.Morning } };
        DeskFlow flow = new(pc, kit, pc.Settings, new FakeDesk.Clock());
        StudentFlow nobody = new(pc, "S-1-5-21-1", new FakeDesk.Clock());
        Window window = Show(new MainView { DataContext = new MainFlow(pc, nobody, flow, isAdministrator: true, _ => { }) }, 774);
        await flow.RefreshAsync();
        Save(window, "gestion");
        await flow.OpenModesCommand.ExecuteAsync(null);
        Save(window, "modes");
        await flow.OpenKitCommand.ExecuteAsync(null);
        Save(window, "trousse");
    }

    [AvaloniaFact]
    public async Task Setup()
    {
        SetupFlow flow = new(new SetupFlowTests.FakePc(), new SetupFlowTests.FakeKit());
        Window window = Show(new SheetView { DataContext = flow });
        await flow.StartAsync();
        for (int page = 0; page < 3; page++)
        {
            await SetupFlowTests.Press(flow, "Continuer");
        }

        Save(window, "installation");
    }

    private static Window Show(Control content, double height = 720)
    {
        Window window = new() { Content = content, Width = 1280, Height = height };
        window.SetRenderScaling(1.5); // Net sur un écran fin, sans peser trop lourd.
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
