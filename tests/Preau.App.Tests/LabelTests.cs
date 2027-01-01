using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Media;
using Avalonia.Platform;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Preau.App.Exam;
using Preau.Core.Settings;

namespace Preau.App.Tests;

public class LabelTests
{
    /// <summary>L'étiquette est sous les yeux de l'élève tout le contrôle : elle ne doit pas gigoter.</summary>
    [AvaloniaTheory]
    [InlineData(FontChoice.Luciole, false)]
    [InlineData(FontChoice.Luciole, true)]
    [InlineData(FontChoice.OpenDyslexic, false)]
    [InlineData(FontChoice.OpenDyslexic, true)]
    public void The_label_grows_once_then_only_a_warning_goes_further_right(FontChoice font, bool isSpaced)
    {
        App app = (App)Application.Current!;
        app.Apply(new Appearance { Font = font, SpacedText = isSpaced });
        try
        {
            ExamFlow flow = new(new FakeDesk(), new PreauSettings(), new FakeDesk.Clock(), _ => { });
            LabelState label = flow.Label;
            label.Mode = "Contrôle";
            LabelView view = new() { DataContext = flow };
            Window window = new() { Content = view, SizeToContent = SizeToContent.WidthAndHeight };
            window.Show();

            double Measure(Action change)
            {
                change();
                Dispatcher.UIThread.RunJobs();
                return view.Bounds.Width;
            }

            double before = Measure(() => label.Ready(null));
            TextBlock text = view.GetVisualDescendants().OfType<TextBlock>().Single(t => t.Classes.Contains("etat") && t.Text == LabelState.NotSavedYet);
            Assert.InRange(((Control)text.Parent!.Parent!).Bounds.Width - text.Bounds.Right, 0, 1); // Pas de vide après « Prêt ».
            Assert.Equal(before, view.UsualWidth);
            Assert.InRange(view.Bounds.Height, 20, 24); // La barre de titre d'une fenêtre agrandie fait 23 points, et les menus de LibreOffice sont juste dessous.
            DateTimeOffset day = new(new DateTime(2027, 1, 5, 0, 0, 0, DateTimeKind.Local));
            double usual = Measure(() => label.Ready(day)); // Le premier enregistrement l'élargit, une seule fois.
            Assert.True(usual > before);
            foreach ((int hour, int minute) in new[] { (8, 0), (9, 59), (10, 11), (11, 11), (14, 48), (20, 0) })
            {
                Assert.Equal(usual, Measure(() => label.Ready(day.AddHours(hour).AddMinutes(minute))));
            }

            Assert.Equal(usual, Measure(label.Save));
            label.Ready(day);
            foreach (ClockDisplay display in new[] { ClockDisplay.Minutes, ClockDisplay.MinutesAndSeconds })
            {
                label.Clock.Display = display;
                double withClock = Measure(() => label.Clock.Begin(day, day));
                foreach (int seconds in new[] { 9, 71, 600, 1445, 3599 })
                {
                    Assert.Equal(withClock, Measure(() => label.Clock.Update(day.AddSeconds(seconds))));
                }

                double afterAnHour = Measure(() => label.Clock.Update(day.AddHours(1)));
                Assert.Equal(display == ClockDisplay.MinutesAndSeconds, afterAnHour > withClock); // « 1:00:00 » n'a pas sa place gardée : le vide se verrait pendant une heure.
                foreach (int seconds in new[] { 4031, 9 * 3600 })
                {
                    Assert.Equal(afterAnHour, Measure(() => label.Clock.Update(day.AddSeconds(seconds))));
                }

                Assert.Equal(withClock, Measure(() => label.Clock.Reset(day.AddMinutes(5))));
                Assert.True(label.CanUndo);
                label.Clock.Begin(day, day);
            }

            Assert.True(Measure(() => label.Clock.Display = ClockDisplay.Hidden) < usual);
            Assert.Equal(usual, Measure(() => label.Clock.Display = ClockDisplay.Minutes));
            Assert.Equal(usual, Measure(() => label.Warn("attention-encre", "Appeler")));

            double wide = Measure(() => label.Warn("ondes", "Débrancher l'appareil qui donne Internet"));
            Assert.True(wide > usual);
            Assert.Equal(usual, view.UsualWidth);
        }
        finally
        {
            app.Apply(new Appearance());
        }
    }

    /// <summary>Le contour suit l'arrondi : ni la couleur du mode, ni « Terminer » ne passent par-dessus.</summary>
    [AvaloniaFact]
    public void The_outline_goes_around_the_lower_corners()
    {
        const int zoom = 4;
        ExamFlow flow = new(new FakeDesk(), new PreauSettings(), new FakeDesk.Clock(), _ => { });
        flow.Label.Mode = "Contrôle";
        LayoutTransformControl view = new() { LayoutTransform = new ScaleTransform(zoom, zoom), Child = new LabelView { DataContext = flow } };
        Window window = new() { Content = view, SizeToContent = SizeToContent.WidthAndHeight };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        AvaloniaHeadlessPlatform.ForceRenderTimerTick();

        using ILockedFramebuffer pixels = window.CaptureRenderedFrame()!.Lock();
        const int middle = 3 * zoom; // Le milieu du trait, sur la diagonale du coin.
        foreach (int x in new[] { middle, pixels.Size.Width - 1 - middle })
        {
            int pixel = System.Runtime.InteropServices.Marshal.ReadInt32(pixels.Address + ((pixels.Size.Height - 1 - middle) * pixels.RowBytes) + (x * 4));
            int[] colors = [pixel & 0xFF, (pixel >> 8) & 0xFF, (pixel >> 16) & 0xFF];
            Assert.All(colors, c => Assert.InRange(c, 0, 0x40));
        }
    }
}
