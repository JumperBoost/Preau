using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Preau.App.Exam;
using Preau.Core.Copies;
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

    [AvaloniaFact]
    public async Task Messages_and_label()
    {
        FakeDesk desk = new();
        desk.Status = desk.Status with { Opening = Opening.OfferPrevious, ModeId = "controle", PreviousActivity = FakeDesk.Morning };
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

    private static ExamFlow Create(FakeDesk desk) => new(desk, new PreauSettings(), new FakeDesk.Clock());

    private static Window Show(Control content)
    {
        Window window = new() { Content = content, Width = 1280, Height = 720 };
        window.Show();
        return window;
    }

    private static void Save(Window window, string name)
    {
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
