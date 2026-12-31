using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Preau.App.Desk;
using Preau.Core.Settings;

namespace Preau.App.Tests;

public class ModesViewTests
{
    [AvaloniaFact]
    public async Task The_names_of_the_modes_stay_in_sight()
    {
        DeskFlow flow = new(new FakePc(), new SetupFlowTests.FakeKit(), new PreauSettings(), new FakeDesk.Clock(), _ => { });
        Window window = new() { Width = 760, Height = 460, Content = new DeskView { DataContext = flow } };
        window.Show();
        await flow.RefreshAsync();
        await flow.OpenModesCommand.ExecuteAsync(null);
        Dispatcher.UIThread.RunJobs();

        ModesView view = window.GetVisualDescendants().OfType<ModesView>().Single();
        ScrollViewer scroll = view.FindControl<ScrollViewer>("Scroll")!;
        Control names = view.FindControl<Control>("Names")!;
        double before = names.TranslatePoint(default, scroll)!.Value.Y;
        scroll.ScrollToEnd();
        Dispatcher.UIThread.RunJobs();

        Assert.True(scroll.Offset.Y > names.Bounds.Y, "La page ne défile pas assez pour cet essai.");
        Assert.InRange(names.TranslatePoint(default, scroll)!.Value.Y, 0, before);
    }
}
