using Avalonia.Controls;
using Avalonia.Data.Converters;
using Avalonia.Media;
using Preau.Core.Settings;

namespace Preau.App;

internal static class Fonts
{
    private const int Smallest = 15;
    private const int Largest = 44;

    public static FontFamily Luciole { get; } = new("avares://Preau/Assets/Polices#Luciole");

    /// <summary>
    /// Pour 100 lettres d'une taille donnée, OpenDyslexic prend la moitié de place en plus que Luciole, et des lignes bien plus hautes.
    /// Un peu plus petite et plus serrée, elle garde ses formes et tient dans les mêmes écrans.
    /// </summary>
    private const double DyslexicSize = 0.86;

    private const double DyslexicLine = 1.42;
    private const double DyslexicSpacing = -0.5;

    private static double _line;

    public static FontFamily OpenDyslexic { get; } = new("avares://Preau/Assets/Polices#OpenDyslexic");

    /// <summary>La hauteur d'une ligne pour une taille de texte. Luciole garde la sienne.</summary>
    public static IValueConverter LineHeight { get; } = new FuncValueConverter<double, double>(size => _line > 0 ? size * _line : double.NaN);

    /// <summary>Les tailles sont écrites dans les écrans pour Luciole, « T18 » pour 18.</summary>
    public static void Use(IResourceDictionary resources, FontChoice choice, bool isSpaced)
    {
        bool isDyslexic = choice == FontChoice.OpenDyslexic;
        _line = isDyslexic ? DyslexicLine : 0;
        for (int size = Smallest; size <= Largest; size++)
        {
            resources[$"T{size}"] = isDyslexic ? size * DyslexicSize : size;
        }

        resources["Police"] = isDyslexic ? OpenDyslexic : Luciole;
        resources["Interlettre"] = isDyslexic ? (isSpaced ? 0 : DyslexicSpacing) : isSpaced ? 0.8 : 0;
        resources["Interligne"] = isSpaced ? 6.0 : 0.0;
    }
}
