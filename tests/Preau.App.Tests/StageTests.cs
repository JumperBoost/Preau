using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Layout;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Preau.App.Desk;
using Preau.Core.Settings;

namespace Preau.App.Tests;

public class StageTests
{
    /// <summary>
    /// La barre de défilement apparaissait, rétrécissait la page, n'était plus utile, disparaissait, et ainsi de suite :
    /// Avalonia abandonnait, et laissait « Voir plus » invisible ou une phrase sans sa fin.
    /// </summary>
    [AvaloniaTheory]
    [InlineData(FontChoice.Luciole, false)]
    [InlineData(FontChoice.Luciole, true)]
    [InlineData(FontChoice.OpenDyslexic, false)]
    [InlineData(FontChoice.OpenDyslexic, true)]
    public async Task The_home_settles_at_every_size(FontChoice font, bool spaced)
    {
        App app = (App)Application.Current!;
        app.Apply(new Appearance { Font = font, SpacedText = spaced });
        try
        {
            DeskFlow flow = new(new FakePc(), new SetupFlowTests.FakeKit(), new PreauSettings(), new FakeDesk.Clock(), _ => { });
            Window window = new() { Content = new DeskView { DataContext = flow } };
            window.Show();
            await flow.RefreshAsync();
            for (window.Height = 610; window.Height <= 730; window.Height += 10)
            {
                for (window.Width = 1050; window.Width < 1320; window.Width += 3)
                {
                    Dispatcher.UIThread.RunJobs();
                    string[] left = [.. window.GetVisualDescendants().OfType<Layoutable>()
                        .Where(l => l.IsEffectivelyVisible && !l.IsArrangeValid).Select(l => (l as TextBlock)?.Text ?? l.GetType().Name)];
                    Assert.True(left.Length == 0, $"{window.Width} x {window.Height} : {string.Join(", ", left)}");
                }
            }
        }
        finally
        {
            app.Apply(new Appearance());
        }
    }
}
