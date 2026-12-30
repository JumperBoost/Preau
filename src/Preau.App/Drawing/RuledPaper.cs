using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace Preau.App.Drawing;

/// <summary>Les lignes d'une feuille d'écolier.</summary>
public sealed class RuledPaper : Control
{
    public static readonly StyledProperty<IBrush?> LineProperty = AvaloniaProperty.Register<RuledPaper, IBrush?>(nameof(Line));

    private const double Spacing = 13;

    static RuledPaper() => AffectsRender<RuledPaper>(LineProperty);

    public IBrush? Line
    {
        get => GetValue(LineProperty);
        set => SetValue(LineProperty, value);
    }

    public override void Render(DrawingContext context)
    {
        if (Line is null)
        {
            return;
        }

        for (double y = Spacing - 1; y < Bounds.Height; y += Spacing)
        {
            context.FillRectangle(Line, new Rect(0, y, Bounds.Width, 1));
        }
    }
}
