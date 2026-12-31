using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Metadata;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.VisualTree;

namespace Preau.App.Drawing;

/// <summary>
/// La table sur laquelle un écran est posé. Son contenu grandit avec la fenêtre, sans jamais devenir trop petit pour être lu :
/// en dessous, c'est la mise en page qui change, avec les pseudo-classes « :etroit » et « :bas ».
/// </summary>
[PseudoClasses(Narrow, Low)]
public sealed class Stage : Decorator
{
    public static readonly StyledProperty<Size> DesignSizeProperty = AvaloniaProperty.Register<Stage, Size>(nameof(DesignSize), new Size(1280, 720));
    public static readonly StyledProperty<double> MinScaleProperty = AvaloniaProperty.Register<Stage, double>(nameof(MinScale), 0.9);
    public static readonly StyledProperty<double> MaxScaleProperty = AvaloniaProperty.Register<Stage, double>(nameof(MaxScale), 1.5);
    public static readonly StyledProperty<double> NarrowWidthProperty = AvaloniaProperty.Register<Stage, double>(nameof(NarrowWidth));
    public static readonly StyledProperty<double> LowHeightProperty = AvaloniaProperty.Register<Stage, double>(nameof(LowHeight));

    private const string Narrow = ":etroit";
    private const string Low = ":bas";
    private const double Roominess = 1.15; // Au-delà, une ligne et son bouton seraient trop loin l'un de l'autre.

    private Size _room;

    static Stage() => AffectsMeasure<Stage>(DesignSizeProperty, MinScaleProperty, MaxScaleProperty, NarrowWidthProperty, LowHeightProperty);

    /// <summary>La place pour laquelle l'écran a été dessiné.</summary>
    public Size DesignSize
    {
        get => GetValue(DesignSizeProperty);
        set => SetValue(DesignSizeProperty, value);
    }

    public double MinScale
    {
        get => GetValue(MinScaleProperty);
        set => SetValue(MinScaleProperty, value);
    }

    public double MaxScale
    {
        get => GetValue(MaxScaleProperty);
        set => SetValue(MaxScaleProperty, value);
    }

    /// <summary>En dessous de cette largeur, une fois l'échelle comptée, l'écran passe sur une colonne.</summary>
    public double NarrowWidth
    {
        get => GetValue(NarrowWidthProperty);
        set => SetValue(NarrowWidthProperty, value);
    }

    /// <summary>En dessous de cette hauteur, l'écran se passe de ce qui n'est pas indispensable.</summary>
    public double LowHeight
    {
        get => GetValue(LowHeightProperty);
        set => SetValue(LowHeightProperty, value);
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        (_, Size room) = Fit(availableSize);
        PseudoClasses.Set(Narrow, room.Width < NarrowWidth);
        PseudoClasses.Set(Low, room.Height < LowHeight);
        if (room != _room)
        {
            // Avalonia ne redessine pas un texte dont le cadre arrondi n'a pas bougé, même si sa mesure a changé :
            // « coupé pendant le contrôle » pouvait perdre sa fin en agrandissant la fenêtre d'un point.
            _room = room;
            foreach (Layoutable part in this.GetVisualDescendants().OfType<Layoutable>())
            {
                part.InvalidateArrange();
            }
        }

        Child?.Measure(room);
        return availableSize;
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        if (Child is { } child)
        {
            (double scale, Size room) = Fit(finalSize);
            child.RenderTransformOrigin = RelativePoint.TopLeft;
            child.RenderTransform = new ScaleTransform(scale, scale);
            child.Arrange(new Rect(new Point((finalSize.Width - (room.Width * scale)) / 2, 0), room));
        }

        return finalSize;
    }

    private (double Scale, Size Room) Fit(Size size)
    {
        if (size.Width <= 0 || size.Height <= 0 || double.IsInfinity(size.Width) || double.IsInfinity(size.Height))
        {
            return (1, DesignSize);
        }

        double scale = Math.Clamp(Math.Min(size.Width / DesignSize.Width, size.Height / DesignSize.Height), MinScale, MaxScale);
        return (scale, new Size(Math.Min(size.Width / scale, DesignSize.Width * Roominess), size.Height / scale));
    }
}
