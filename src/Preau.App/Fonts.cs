using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Data.Converters;
using Avalonia.Media;
using Preau.Core.Settings;

namespace Preau.App;

/// <summary>Les deux polices, réglées pour tenir dans les mêmes écrans et pour que leur texte soit au milieu de sa ligne.</summary>
internal static class Fonts
{
    private const int Smallest = 15;
    private const int Largest = 44;

    /// <summary>
    /// Pour 100 lettres d'une taille donnée, OpenDyslexic prend la moitié de place en plus que Luciole, et des lignes bien plus hautes.
    /// Un peu plus petite et plus serrée, elle garde ses formes et tient dans les mêmes écrans.
    /// </summary>
    private const double DyslexicSize = 0.86;

    private const double DyslexicSpacing = -0.5;
    private const double ExtraLine = 0.3; // « Texte espacé »

    private static readonly LineShape LucioleShape = new(Line: 1.22, Baseline: 0.893, Capital: 0.763, Compact: 0);
    private static readonly LineShape DyslexicShape = new(Line: 1.42, Baseline: 1.3, Capital: 0.85, Compact: 0.4);

    /// <summary>Mesures d'une police, pour une taille de 1.</summary>
    /// <param name="Line">Hauteur d'une ligne normale.</param>
    /// <param name="Baseline">Du haut de cette ligne au pied des lettres.</param>
    /// <param name="Capital">Hauteur d'une majuscule.</param>
    /// <param name="Compact">Ce qui manque à cette ligne pour contenir toute la police : Avalonia ne descend pas le texte avant.</param>
    private sealed record LineShape(double Line, double Baseline, double Capital, double Compact)
    {
        /// <summary>De combien descendre le texte pour que ses majuscules soient au milieu de la ligne.</summary>
        public double FindShift(double line)
        {
            double extra = Math.Max(0, line - Line - Compact);
            return (line / 2) - (Baseline + (extra / 2) - (Capital / 2));
        }
    }

    public static FontFamily Luciole { get; } = new("avares://Preau/Assets/Polices#Luciole");

    public static FontFamily OpenDyslexic { get; } = new("avares://Preau/Assets/Polices#OpenDyslexic");

    /// <summary>Taille du texte et hauteur de ligne pour une taille de 1, vers une hauteur de ligne.</summary>
    public static IMultiValueConverter LineHeight { get; } = new Multiply(height => height);

    /// <summary>Taille du texte et décalage pour une taille de 1, vers un déplacement. Sans cela, le texte est trop haut dans les boutons.</summary>
    public static IMultiValueConverter Shift { get; } = new Multiply(offset => new TranslateTransform(0, offset));

    /// <summary>Les tailles sont écrites dans les écrans pour Luciole, « T18 » pour 18.</summary>
    public static void Use(IResourceDictionary resources, FontChoice choice, bool isSpaced)
    {
        bool isDyslexic = choice == FontChoice.OpenDyslexic;
        for (int size = Smallest; size <= Largest; size++)
        {
            resources[$"T{size}"] = isDyslexic ? size * DyslexicSize : size;
        }

        LineShape shape = isDyslexic ? DyslexicShape : LucioleShape;
        double line = shape.Line + (isSpaced ? ExtraLine : 0);
        resources["Police"] = isDyslexic ? OpenDyslexic : Luciole;
        resources["Interlettre"] = isDyslexic ? (isSpaced ? 0 : DyslexicSpacing) : isSpaced ? 0.8 : 0;
        resources["HauteurDeLigne"] = line;
        resources["Descente"] = shape.FindShift(line);
    }

    private sealed class Multiply(Func<double, object> finish) : IMultiValueConverter
    {
        public object? Convert(IList<object?> values, Type targetType, object? parameter, CultureInfo culture) =>
            values is [double size, double factor] ? finish(size * factor) : AvaloniaProperty.UnsetValue;
    }
}
