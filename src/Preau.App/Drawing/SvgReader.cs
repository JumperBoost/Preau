using System.Globalization;
using System.Xml.Linq;
using Avalonia;
using Avalonia.Media;
using Avalonia.Media.Immutable;

namespace Preau.App.Drawing;

/// <summary>
/// Lit les dessins de Préau. Ne comprend que ce qu'ils utilisent : groupes, rectangles, cercles, tracés et textes.
/// Évite une bibliothèque SVG complète, plus lourde que tout le reste de l'application.
/// </summary>
internal static class SvgReader
{
    /// <param name="find">Donne la couleur d'un nom du thème, comme « encre ». Le reste est écrit en hexadécimal.</param>
    public static (DrawingGroup Drawing, Size Size) Read(Stream stream, Func<string, Color> find)
    {
        XElement root = XDocument.Load(stream).Root!;
        double[] box = [.. ((string)root.Attribute("viewBox")!).Split(' ').Select(Number)];
        return (Group(root, new Style { Find = find }), new Size(box[2], box[3]));
    }

    /// <summary>Ce qu'un élément transmet à ceux qu'il contient.</summary>
    private sealed record Style
    {
        public required Func<string, Color> Find { get; init; }

        public string Fill { get; init; } = "#000000";

        public string Stroke { get; init; } = "none";

        public double StrokeWidth { get; init; } = 1;

        public PenLineCap Cap { get; init; } = PenLineCap.Flat;

        public PenLineJoin Join { get; init; } = PenLineJoin.Miter;

        public string? Dash { get; init; }

        public Style With(XElement element) => this with
        {
            Fill = (string?)element.Attribute("fill") ?? Fill,
            Stroke = (string?)element.Attribute("stroke") ?? Stroke,
            StrokeWidth = Value(element, "stroke-width", StrokeWidth),
            Cap = (string?)element.Attribute("stroke-linecap") == "round" ? PenLineCap.Round : Cap,
            Join = (string?)element.Attribute("stroke-linejoin") == "round" ? PenLineJoin.Round : Join,
            Dash = (string?)element.Attribute("stroke-dasharray") ?? Dash,
        };

        public IBrush? Brush => Fill == "none" ? null : Solid(Fill);

        public IPen? Pen => Stroke == "none" ? null : new Pen(
            Solid(Stroke),
            StrokeWidth,
            Dash is null ? null : new DashStyle(Dash.Split(' ', ',').Select(d => Number(d) / StrokeWidth), 0),
            Cap,
            Join);

        private ImmutableSolidColorBrush Solid(string color) => new ImmutableSolidColorBrush(color[0] == '#' ? Color.Parse(color) : Find(color));
    }

    private static DrawingGroup Group(XElement element, Style style)
    {
        DrawingGroup group = new() { Opacity = Value(element, "opacity", 1), Transform = Transform(element) };
        Style inner = style.With(element);
        foreach (XElement child in element.Elements())
        {
            if (child.Name.LocalName is "g" or "svg")
            {
                group.Children.Add(Group(child, inner));
            }
            else if (Shape(child, inner.With(child)) is { } shape)
            {
                group.Children.Add(Wrap(child, shape));
            }
        }

        return group;
    }

    private static Avalonia.Media.Drawing Wrap(XElement element, GeometryDrawing shape)
    {
        double opacity = Value(element, "opacity", 1);
        Transform? transform = Transform(element);
        return opacity >= 1 && transform is null ? shape : new DrawingGroup { Opacity = opacity, Transform = transform, Children = { shape } };
    }

    private static GeometryDrawing? Shape(XElement element, Style style)
    {
        Geometry? geometry = element.Name.LocalName switch
        {
            "path" => Path(element),
            "rect" => Rectangle(element),
            "circle" => Circle(element),
            "text" => Text(element, style),
            _ => null,
        };
        return geometry is null ? null : new GeometryDrawing { Geometry = geometry, Brush = style.Brush, Pen = style.Pen };
    }

    private static StreamGeometry Path(XElement element)
    {
        string rule = (string?)element.Attribute("fill-rule") == "evenodd" ? "F0 " : "F1 ";
        return StreamGeometry.Parse(rule + (string)element.Attribute("d")!);
    }

    private static RectangleGeometry Rectangle(XElement element)
    {
        double radius = Value(element, "rx", 0);
        Rect rect = new(Value(element, "x", 0), Value(element, "y", 0), Value(element, "width", 0), Value(element, "height", 0));
        return new RectangleGeometry(rect, radius, radius);
    }

    private static EllipseGeometry Circle(XElement element)
    {
        double radius = Value(element, "r", 0);
        Point centre = new(Value(element, "cx", 0), Value(element, "cy", 0));
        return new EllipseGeometry(new Rect(centre.X - radius, centre.Y - radius, radius * 2, radius * 2));
    }

    private static Geometry? Text(XElement element, Style style)
    {
        FormattedText text = new(
            element.Value,
            CultureInfo.InvariantCulture,
            FlowDirection.LeftToRight,
            new Typeface(Fonts.Luciole, FontStyle.Normal, FontWeight.Bold),
            Value(element, "font-size", 16),
            style.Brush);
        double shift = (string?)element.Attribute("text-anchor") switch { "middle" => text.Width / 2, "end" => text.Width, _ => 0 };
        return text.BuildGeometry(new Point(Value(element, "x", 0) - shift, Value(element, "y", 0) - text.Baseline));
    }

    /// <summary>« translate(…) rotate(…) » : le dernier écrit s'applique en premier.</summary>
    private static MatrixTransform? Transform(XElement element)
    {
        if ((string?)element.Attribute("transform") is not { } text)
        {
            return null;
        }

        Matrix result = Matrix.Identity;
        foreach (string part in text.Split(')', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Reverse())
        {
            int open = part.IndexOf('(', StringComparison.Ordinal);
            double[] v = [.. part[(open + 1)..].Split([' ', ','], StringSplitOptions.RemoveEmptyEntries).Select(Number)];
            result *= part[..open] switch
            {
                "translate" => Matrix.CreateTranslation(v[0], v.Length > 1 ? v[1] : 0),
                "scale" => Matrix.CreateScale(v[0], v.Length > 1 ? v[1] : v[0]),
                "rotate" => Rotation(v),
                _ => throw new NotSupportedException(part),
            };
        }

        return new MatrixTransform(result);
    }

    private static Matrix Rotation(double[] v)
    {
        Matrix rotation = Matrix.CreateRotation(v[0] * Math.PI / 180);
        return v.Length < 3 ? rotation : Matrix.CreateTranslation(-v[1], -v[2]) * rotation * Matrix.CreateTranslation(v[1], v[2]);
    }

    private static double Value(XElement element, string name, double otherwise) =>
        (string?)element.Attribute(name) is { } text ? Number(text) : otherwise;

    private static double Number(string text) => double.Parse(text, CultureInfo.InvariantCulture);
}
