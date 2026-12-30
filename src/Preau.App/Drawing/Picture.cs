using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Platform;

namespace Preau.App.Drawing;

/// <summary>Affiche un dessin de Assets/Dessins : <c>&lt;d:Picture Source="coche" /&gt;</c>.</summary>
public sealed class Picture : Control
{
    public static readonly StyledProperty<string?> SourceProperty = AvaloniaProperty.Register<Picture, string?>(nameof(Source));

    private static readonly Dictionary<string, (DrawingGroup Drawing, Size Size)> Cache = [];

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

        if (!Cache.TryGetValue(name, out (DrawingGroup, Size) picture))
        {
            using Stream stream = AssetLoader.Open(new Uri($"avares://Preau/Assets/Dessins/{name}.svg"));
            Cache[name] = picture = SvgReader.Read(stream);
        }

        return picture;
    }
}
