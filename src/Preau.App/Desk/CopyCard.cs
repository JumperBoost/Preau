using System.Globalization;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using Preau.Core.Copies;
using Preau.Core.Settings;

namespace Preau.App.Desk;

/// <summary>Une copie gardée, telle qu'on la montre : une feuille à la couleur de son mode.</summary>
/// <param name="showsOwner">Vrai quand les copies de plusieurs élèves se suivent.</param>
internal sealed class CopyCard(StoredCopy copy, PreauSettings settings, int index, bool showsOwner = false)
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

    /// <summary>L'élève, ou null si toutes les copies sont à la même personne.</summary>
    public string? Owner { get; } = showsOwner ? settings.FindStudent(copy.StudentId)?.Label : null;

    public string Date => Day(Start);

    public string LongDate => Capital(Start.ToString("dddd ", French)) + Date;

    public string DayName => Capital(Start.ToString("dddd ", French)) + DayNumber(Start);

    public string Month => Capital(Start.ToString(Start.Year == DateTime.Now.Year ? "MMMM" : "MMMM yyyy", French));

    public string Time => Start.ToString("H' h 'mm", French);

    /// <summary>« 14 h 10 », ou « 14 h 10, Camille » s'il faut dire de qui elle est.</summary>
    public string OwnedTime => Owner is null ? Time : $"{Time}, {Owner}";

    public bool IsOnKey => copy.Record.DeliveredToKey;

    /// <summary>Il reste à la copier. Une séance sans réponse n'a rien à rendre.</summary>
    public bool IsWaitingForKey => !IsOnKey && !IsUnanswered;

    public bool IsUnanswered => copy.Record.IsUnanswered && !IsOnKey;

    public string KeyText => IsOnKey ? "Sur une clé" : IsUnanswered ? "Sans réponse" : "Pas sur une clé";

    private static int PositionOf(PreauSettings settings, string mode) =>
        Math.Max(0, settings.Modes.Select((m, i) => (m.Name, i)).FirstOrDefault(m => m.Name == mode).i);

    /// <summary>« 1er janvier ».</summary>
    public static string Day(DateTime date) => DayNumber(date) + date.ToString(" MMMM", French);

    private static string DayNumber(DateTime date) => date.Day == 1 ? "1er" : date.Day.ToString(French);

    private static string Capital(string text) => char.ToUpper(text[0], French) + text[1..];
}

internal static class Colors
{
    public static IBrush Of(string hex) => new ImmutableSolidColorBrush(Color.Parse(hex));
}
