using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.TextFormatting;
using Avalonia.VisualTree;

namespace Preau.App.Tests;

/// <summary>Cherche les textes qu'on ne peut pas lire : coupés, sortis de leur place ou superposés.</summary>
internal static class TextFit
{
    private const double Tolerance = 4;

    public static IReadOnlyList<string> FindProblems(Window window)
    {
        List<(string Text, Rect Area)> seen = [];
        List<string> problems = [];
        foreach (ScrollViewer page in window.GetVisualDescendants().OfType<ScrollViewer>())
        {
            bool isInside = page.FindAncestorOfType<ScrollViewer>() is not null || page.FindAncestorOfType<TextBox>() is not null;
            if (!isInside && page.IsEffectivelyVisible && page.TransformToVisual(window) is { } place
                && new Rect(page.Bounds.Size).TransformToAABB(place) is var slot && slot.Bottom > FindVisible(page, window).Bottom + Tolerance)
            {
                problems.Add($"page dont le bas ne s'atteint pas : {page.Bounds}");
            }
        }

        foreach (TextBlock block in window.GetVisualDescendants().OfType<TextBlock>())
        {
            string text = block.Text ?? block.Inlines?.Text ?? "";
            if (string.IsNullOrWhiteSpace(text) || !block.IsEffectivelyVisible || block.TransformToVisual(window) is not { } matrix)
            {
                continue;
            }

            IReadOnlyList<TextLine> lines = block.TextLayout.TextLines;
            if (lines.Sum(l => l.Length) < text.Length && block.TextTrimming == TextTrimming.None)
            {
                problems.Add($"lignes perdues : {text}");
            }

            int end = 0;
            foreach (TextLine line in lines.SkipLast(1))
            {
                end += line.Length;
                if (end < text.Length && char.IsLetter(text[end - 1]) && char.IsLetter(text[end]))
                {
                    problems.Add($"mot coupé : {text}");
                    break;
                }
            }

            Rect[] parts = [.. block.TextLayout.HitTestTextRange(0, text.Length)];
            if (parts.Length == 0)
            {
                problems.Add($"sans place : {text}");
                continue;
            }

            Rect inside = parts.Aggregate((a, b) => a.Union(b));
            inside = inside.WithWidth(Math.Min(inside.Width, lines.Max(l => l.Width))); // Sans l'espace qui finit une ligne.
            Rect area = inside.TransformToAABB(matrix);
            Rect visible = FindVisible(block, window);
            bool isScrolled = block.FindAncestorOfType<ScrollViewer>() is not null;
            if (visible.Width <= 0 || visible.Height <= 0 || !visible.Intersects(area))
            {
                if (!isScrolled)
                {
                    problems.Add($"caché : {text}");
                }

                continue; // Sinon, plus bas dans une page qui défile.
            }

            if (area.Left < visible.Left - Tolerance || area.Right > visible.Right + Tolerance
                || (!isScrolled && (area.Top < visible.Top - Tolerance || area.Bottom > visible.Bottom + Tolerance)))
            {
                problems.Add(string.Create(CultureInfo.InvariantCulture, $"dépasse : {text} ({area} dans {visible})"));
            }

            if (block.FindAncestorOfType<Button>() is { } button && button.TransformToVisual(window) is { } place)
            {
                if (button.FindAncestorOfType<WrapPanel>() is { } row && button.TranslatePoint(new Point(0, button.Bounds.Height), row) is { } bottom && bottom.Y > row.Bounds.Height + Tolerance)
                {
                    problems.Add($"bouton sous sa rangée : {text}");
                }

                Rect slot = new Rect(button.Bounds.Size).TransformToAABB(place);
                if (area.Top < slot.Top - Tolerance || area.Bottom > slot.Bottom + Tolerance)
                {
                    problems.Add($"dépasse du bouton : {text}");
                }
            }

            if (block.GetVisualParent() is { } parent && block.Bounds.Right > parent.Bounds.Width + Tolerance)
            {
                problems.Add($"dépasse de sa place : {text}");
            }

            Rect shown = area.Intersect(visible);
            foreach ((string other, Rect otherArea) in seen)
            {
                Rect both = shown.Intersect(otherArea);
                if (both.Width > Tolerance && both.Height > Tolerance)
                {
                    problems.Add(string.Create(CultureInfo.InvariantCulture, $"superposés : {other} / {text}"));
                }
            }

            seen.Add((text, shown));
        }

        return problems;
    }

    /// <summary>Ce que les cadres qui coupent leur contenu laissent voir.</summary>
    private static Rect FindVisible(Visual block, Window window)
    {
        Rect visible = new(window.ClientSize);
        foreach (Visual parent in block.GetVisualAncestors())
        {
            if (parent.ClipToBounds && parent.TransformToVisual(window) is { } matrix)
            {
                visible = visible.Intersect(new Rect(parent.Bounds.Size).TransformToAABB(matrix));
            }
        }

        return visible;
    }
}
