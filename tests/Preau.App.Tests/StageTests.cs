using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Preau.App.Desk;
using Preau.Core.Settings;

namespace Preau.App.Tests;

public class StageTests
{
    /// <summary>Avalonia gardait l'ancienne place d'un texte remesuré, et en perdait la fin à certaines largeurs.</summary>
    [AvaloniaFact]
    public async Task A_resized_window_never_loses_the_end_of_a_text()
    {
        App app = (App)Application.Current!;
        app.Apply(new Appearance { Font = FontChoice.OpenDyslexic, SpacedText = true });
        try
        {
            DeskFlow flow = new(new FakePc(), new SetupFlowTests.FakeKit(), new PreauSettings(), new FakeDesk.Clock(), _ => { });
            Window window = new() { Width = 1250, Height = 711, Content = new DeskView { DataContext = flow } };
            window.Show();
            await flow.RefreshAsync();
            for (; window.Width < 1320; window.Width++)
            {
                Dispatcher.UIThread.RunJobs();
                TextBlock[] cut = [.. window.GetVisualDescendants().OfType<TextBlock>()
                    .Where(t => t.IsEffectivelyVisible && t.TextLayout.TextLines.Sum(l => l.Length) < t.Text?.Length)];
                Assert.True(cut.Length == 0, $"{window.Width} : {string.Join(", ", cut.Select(t => t.Text))}");
            }
        }
        finally
        {
            app.Apply(new Appearance());
        }
    }
}
