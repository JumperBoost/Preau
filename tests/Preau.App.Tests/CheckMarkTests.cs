using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Media;
using Avalonia.Platform;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Preau.App.Drawing;
using Preau.App.Exam;
using Preau.Core.Settings;

namespace Preau.App.Tests;

public class CheckMarkTests
{
    /// <summary>Comme sur une copie : le surligneur d'abord, le stylo par-dessus.</summary>
    [AvaloniaFact]
    public async Task A_check_mark_goes_over_the_highlighter()
    {
        ExamFlow flow = new(new FakeDesk(), new PreauSettings(), new FakeDesk.Clock(), _ => { });
        const int zoom = 3;
        LayoutTransformControl view = new() { LayoutTransform = new ScaleTransform(zoom, zoom), Child = new ExamView { DataContext = flow } };
        Window window = new() { Width = 1366 * zoom, Height = 768 * zoom, Content = view };
        window.Show();
        await flow.StartAsync();
        Dispatcher.UIThread.RunJobs();
        AvaloniaHeadlessPlatform.ForceRenderTimerTick();

        Rect Place(Control control) => new Rect(control.Bounds.Size).TransformToAABB(control.TransformToVisual(window)!.Value);
        Control[] shown = [.. window.GetVisualDescendants().OfType<Control>().Where(c => c.IsEffectivelyVisible)];
        Rect both = Place(shown.OfType<Picture>().Single(p => p.Source == "coche-case"))
            .Intersect(Place(shown.Single(c => c.Classes.Contains("fluo") && c.Classes.Contains("choisi"))));

        using ILockedFramebuffer pixels = window.CaptureRenderedFrame()!.Lock();
        int ink = 0;
        for (int y = (int)both.Y + 1; y < (int)both.Bottom; y++)
        {
            for (int x = (int)both.X + 1; x < (int)both.Right; x++)
            {
                int pixel = System.Runtime.InteropServices.Marshal.ReadInt32(pixels.Address + (y * pixels.RowBytes) + (x * 4));
                ink += (pixel & 0xFF) < 0xC0 && ((pixel >> 16) & 0xFF) < 0xC0 ? 1 : 0; // Ni le blanc du papier, ni le jaune du surligneur.
            }
        }

        Assert.True(ink > 40, $"{ink} points d'encre");
    }
}
