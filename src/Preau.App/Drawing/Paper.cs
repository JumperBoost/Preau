using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace Preau.App.Drawing;

/// <summary>Une feuille posée sur la table, avec son ombre et sa marge rouge.</summary>
public sealed class Paper : Decorator
{
    public static readonly StyledProperty<IBrush?> BackgroundProperty = Border.BackgroundProperty.AddOwner<Paper>();
    public static readonly StyledProperty<IBrush?> ShadowProperty = AvaloniaProperty.Register<Paper, IBrush?>(nameof(Shadow));
    public static readonly StyledProperty<IBrush?> MarginLineProperty = AvaloniaProperty.Register<Paper, IBrush?>(nameof(MarginLine));
    public static readonly StyledProperty<double> MarginWidthProperty = AvaloniaProperty.Register<Paper, double>(nameof(MarginWidth));
    public static readonly StyledProperty<bool> IsLongProperty = AvaloniaProperty.Register<Paper, bool>(nameof(IsLong));

    private const double ShadowOffset = 13;
    private const double LineWidth = 2;
    private const double Beyond = 2000;

    static Paper()
    {
        AffectsRender<Paper>(BackgroundProperty, ShadowProperty, MarginLineProperty, MarginWidthProperty, IsLongProperty);
        ClipToBoundsProperty.OverrideDefaultValue<Paper>(false);
    }

    public IBrush? Background
    {
        get => GetValue(BackgroundProperty);
        set => SetValue(BackgroundProperty, value);
    }

    public IBrush? Shadow
    {
        get => GetValue(ShadowProperty);
        set => SetValue(ShadowProperty, value);
    }

    public IBrush? MarginLine
    {
        get => GetValue(MarginLineProperty);
        set => SetValue(MarginLineProperty, value);
    }

    /// <summary>Zéro : pas de marge.</summary>
    public double MarginWidth
    {
        get => GetValue(MarginWidthProperty);
        set => SetValue(MarginWidthProperty, value);
    }

    /// <summary>La feuille dépasse en bas de la fenêtre.</summary>
    public bool IsLong
    {
        get => GetValue(IsLongProperty);
        set => SetValue(IsLongProperty, value);
    }

    public override void Render(DrawingContext context)
    {
        Rect sheet = new(0, 0, Bounds.Width, Bounds.Height + (IsLong ? Beyond : 0));
        Fill(context, Shadow, sheet.Translate(new Vector(ShadowOffset, ShadowOffset)));
        Fill(context, Background, sheet);
        if (MarginWidth > 0)
        {
            Fill(context, MarginLine, sheet.WithX(MarginWidth).WithWidth(LineWidth));
        }
    }

    private static void Fill(DrawingContext context, IBrush? brush, Rect area)
    {
        if (brush is not null)
        {
            context.FillRectangle(brush, area);
        }
    }
}
