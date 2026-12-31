using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Immutable;

namespace Preau.App.Drawing;

/// <summary>La fermeture éclair de la trousse, sur toute sa largeur.</summary>
public sealed class Zipper : Control
{
    private const double Edge = 14;
    private const double Step = 9;

    private static readonly IBrush Teeth = new ImmutableSolidColorBrush(Color.Parse("#8C95A8"));
    private static readonly IBrush Thread = new ImmutableSolidColorBrush(Color.Parse("#EDF0F5"));
    private static readonly IBrush Slider = new ImmutableSolidColorBrush(Color.Parse("#FFE24D"));

    public override void Render(DrawingContext context)
    {
        for (double x = Edge; x < Bounds.Width - Edge; x += Step)
        {
            context.FillRectangle(Teeth, new Rect(x - 1.5, 6, 3, 10));
        }

        context.FillRectangle(Thread, new Rect(8, 10, Math.Max(0, Bounds.Width - 18), 2));
        context.FillRectangle(Slider, new Rect(Bounds.Width - 78, 5, 40, 15), 5);
    }
}
