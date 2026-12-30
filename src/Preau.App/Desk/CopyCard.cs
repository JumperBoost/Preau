using System.Globalization;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using Preau.Core.Copies;
using Preau.Core.Settings;

namespace Preau.App.Desk;

/// <summary>Une copie gardée, telle qu'on la montre : une feuille à la couleur de son mode.</summary>
internal sealed class CopyCard(StoredCopy copy, PreauSettings settings, int index)
{
    private static readonly CultureInfo French = CultureInfo.GetCultureInfo("fr-FR");
    private static readonly double[] Tilts = [-2, 1.5, 2];

    private DateTime Start => copy.Record.Start.LocalDateTime;

    public StoredCopy Copy => copy;

    public string Mode => copy.Record.ModeName;

    public IBrush Color { get; } = Colors.Of(settings.Modes.FirstOrDefault(m => m.Name == copy.Record.ModeName)?.Color ?? "#5C6785");

    /// <summary>Le dessin suit le mode, pour reconnaître une copie de maths d'un coup d'œil.</summary>
    public string Picture { get; } = "copie-" + (PositionOf(settings, copy.Record.ModeName) % 3 + 1).ToString(CultureInfo.InvariantCulture);

    public double Tilt { get; } = Tilts[index % Tilts.Length];

    public string Date => Day(Start) + Start.ToString(" MMMM", French);

    public string LongDate => Capital(Start.ToString("dddd ", French)) + Date;

    public string DayName => Capital(Start.ToString("dddd ", French)) + Day(Start);

    public string Month => Capital(Start.ToString(Start.Year == DateTime.Now.Year ? "MMMM" : "MMMM yyyy", French));

    public string Time => Start.ToString("H' h 'mm", French);

    public bool IsOnKey => copy.Record.DeliveredToKey;

    public string KeyText => IsOnKey ? "Sur une clé" : "Pas sur une clé";

    private static int PositionOf(PreauSettings settings, string mode) =>
        Math.Max(0, settings.Modes.Select((m, i) => (m.Name, i)).FirstOrDefault(m => m.Name == mode).i);

    private static string Day(DateTime date) => date.Day == 1 ? "1er" : date.Day.ToString(French);

    private static string Capital(string text) => char.ToUpper(text[0], French) + text[1..];
}

internal static class Colors
{
    public static IBrush Of(string hex) => new ImmutableSolidColorBrush(Color.Parse(hex));
}
