using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Platform;
using Avalonia.Styling;

namespace Preau.App.Drawing;

/// <summary>Affiche un dessin de Assets/Dessins : <c>&lt;d:Picture Source="coche" /&gt;</c>.</summary>
public sealed class Picture : Control
{
    public static readonly StyledProperty<string?> SourceProperty = AvaloniaProperty.Register<Picture, string?>(nameof(Source));

    private static readonly Dictionary<(string Name, ThemeVariant Theme), (DrawingGroup Drawing, Size Size)> Cache = [];

    private static readonly Dictionary<string, string> ThemeColors = new()
    {
        ["encre"] = "Encre",
        ["stylo"] = "Stylo",
        ["rouge"] = "Rouge",
        ["rougetexte"] = "RougeTexte",
        ["surplein"] = "SurPlein",
    };

    static Picture()
    {
        AffectsMeasure<Picture>(SourceProperty);
        AffectsRender<Picture>(SourceProperty);
    }

    public string? Source
    {
        get => GetValue(SourceProperty);
        set => SetValue(SourceProperty, value);
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == ThemeVariantScope.ActualThemeVariantProperty)
        {
            InvalidateVisual();
        }
    }

    public override void Render(DrawingContext context)
    {
        if (Load() is not { } picture)
        {
            return;
        }

        double scale = Math.Min(Bounds.Width / picture.Size.Width, Bounds.Height / picture.Size.Height);
        using (context.PushTransform(Matrix.CreateScale(scale, scale)))
        {
            picture.Drawing.Draw(context);
        }
    }

    protected override Size MeasureOverride(Size availableSize) => Load()?.Size ?? default;

    private (DrawingGroup Drawing, Size Size)? Load()
    {
        if (Source is not { Length: > 0 } name)
        {
            return null;
        }

        if (!Cache.TryGetValue((name, ActualThemeVariant), out (DrawingGroup, Size) picture))
        {
            using Stream stream = AssetLoader.Open(new Uri($"avares://Preau/Assets/Dessins/{name}.svg"));
            Cache[(name, ActualThemeVariant)] = picture = SvgReader.Read(stream, FindColor);
        }

        return picture;
    }

    /// <summary>Les signes posés sur le papier suivent le thème : une encre foncée ne se verrait pas sur un papier foncé.</summary>
    private Color FindColor(string name) =>
        ThemeColors.TryGetValue(name, out string? key) && this.TryFindResource(key, ActualThemeVariant, out object? found) && found is ISolidColorBrush brush
            ? brush.Color
            : throw new ArgumentException($"Couleur inconnue : {name}");
}
