using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Threading;
using Preau.Core.Settings;

namespace Preau.App.Tests;

public class ButtonTextTests
{
    private const int Size = 200;

    /// <summary>Mesuré sur l'encre, car chaque police place ses lettres à sa façon dans la ligne.</summary>
    [AvaloniaTheory]
    [InlineData(FontChoice.Luciole, false)]
    [InlineData(FontChoice.Luciole, true)]
    [InlineData(FontChoice.OpenDyslexic, false)]
    [InlineData(FontChoice.OpenDyslexic, true)]
    public void Capitals_are_in_the_middle_of_a_button(FontChoice font, bool isSpaced)
    {
        App app = (App)Application.Current!;
        app.Apply(new Appearance { Font = font, SpacedText = isSpaced });
        try
        {
            Button button = new() { Classes = { "preau" }, Content = "HHH", Height = Size, Width = Size, FontSize = 40 };
            button.Bind(Button.FontFamilyProperty, button.GetResourceObservable("Police"));
            Window window = new() { Width = Size, Height = Size, Background = Brushes.Red, Content = button };
            window.Show();
            Dispatcher.UIThread.RunJobs();
            AvaloniaHeadlessPlatform.ForceRenderTimerTick();

            (int top, int bottom) = FindInk(window.CaptureRenderedFrame()!);
            Assert.True(bottom > top, "Aucune lettre dessinée");
            Assert.InRange((top + bottom + 1) / 2.0, (Size / 2.0) - 1.5, (Size / 2.0) + 1.5);
        }
        finally
        {
            app.Apply(new Appearance());
        }
    }

    /// <summary>La première et la dernière ligne qui ont une lettre blanche sur le fond du bouton.</summary>
    private static (int Top, int Bottom) FindInk(WriteableBitmap frame)
    {
        using ILockedFramebuffer pixels = frame.Lock();
        byte[] line = new byte[pixels.RowBytes];
        (int top, int bottom) = (-1, -1);
        for (int y = 0; y < pixels.Size.Height; y++)
        {
            System.Runtime.InteropServices.Marshal.Copy(pixels.Address + (y * pixels.RowBytes), line, 0, line.Length);
            bool hasInk = Enumerable.Range(20, Size - 40).Any(x => line[x * 4] > 200 && line[(x * 4) + 1] > 200 && line[(x * 4) + 2] > 200);
            if (hasInk)
            {
                (top, bottom) = (top < 0 ? y : top, y);
            }
        }

        return (top, bottom);
    }
}
