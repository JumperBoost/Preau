using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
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
    public void The_label_keeps_its_width_and_only_a_warning_goes_further_right(FontChoice font, bool isSpaced)
    {
        App app = (App)Application.Current!;
        app.Apply(new Appearance { Font = font, SpacedText = isSpaced });
        try
        {
            ExamFlow flow = new(new FakeDesk(), new PreauSettings(), new FakeDesk.Clock());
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

            double usual = Measure(() => label.Ready(null));
            Assert.InRange(view.Bounds.Height, 20, 24); // La barre de titre d'une fenêtre agrandie fait 23 points, et les menus de LibreOffice sont juste dessous.
            DateTimeOffset day = new(new DateTime(2027, 1, 5, 0, 0, 0, DateTimeKind.Local));
            foreach ((int hour, int minute) in new[] { (8, 0), (9, 59), (10, 11), (11, 11), (14, 48), (20, 0) })
            {
                Assert.Equal(usual, Measure(() => label.Ready(day.AddHours(hour).AddMinutes(minute))));
            }

            Assert.Equal(usual, Measure(label.Save));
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
}
