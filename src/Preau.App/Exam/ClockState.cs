using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using Preau.Core.Settings;

namespace Preau.App.Exam;

/// <summary>
/// Le chronomètre de l'étiquette. Il compte depuis un instant que le service garde : ni une panne ni un redémarrage ne l'arrêtent.
/// Il ne sert qu'à l'élève, et ne reste nulle part après le contrôle.
/// </summary>
internal sealed partial class ClockState : ObservableObject
{
    private static readonly TimeSpan UndoDelay = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan Second = TimeSpan.FromSeconds(1);
    private static readonly TimeSpan Minute = TimeSpan.FromMinutes(1);

    private DateTimeOffset _start;
    private DateTimeOffset _before;
    private DateTimeOffset _undoEnd;

    /// <summary>Choisi par l'élève dans ses préférences.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsShown), nameof(WidestShort), nameof(WidestLong))]
    public partial ClockDisplay Display { get; set; }

    public bool IsShown => Display != ClockDisplay.Hidden;

    /// <summary>« 24 min », « 1 h 05 », « 24:05 » ou « 1:05:12 ».</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(SpokenName))]
    public partial string Text { get; private set; } = "";

    /// <summary>Le plus large des temps avant une heure, puis après : l'étiquette garde leur place.</summary>
    public string WidestShort => Display == ClockDisplay.Minutes ? "00 min" : "00:00";

    public string WidestLong => Display == ClockDisplay.Minutes ? "0 h 00" : "0:00:00";

    public string SpokenName => $"Temps passé : {Text}. Remettre à zéro";

    /// <summary>Vrai pendant dix secondes après une remise à zéro : un clic malheureux se rattrape.</summary>
    [ObservableProperty]
    public partial bool CanUndo { get; private set; }

    public void Begin(DateTimeOffset start, DateTimeOffset now)
    {
        (_start, CanUndo) = (start, false);
        Update(now);
    }

    /// <returns>Le nouvel instant de départ, à garder.</returns>
    public DateTimeOffset Reset(DateTimeOffset now)
    {
        (_before, _start, _undoEnd, CanUndo) = (_start, now, now + UndoDelay, true);
        Update(now);
        return _start;
    }

    /// <inheritdoc cref="Reset"/>
    public DateTimeOffset Undo(DateTimeOffset now)
    {
        Begin(_before, now);
        return _start;
    }

    /// <returns>Dans combien de temps ce qui est affiché changera.</returns>
    public TimeSpan Update(DateTimeOffset now)
    {
        CanUndo &= now < _undoEnd;
        TimeSpan passed = now > _start ? now - _start : TimeSpan.Zero; // L'horloge du PC a pu être remise à l'heure.
        bool hasSeconds = Display == ClockDisplay.MinutesAndSeconds;
        int hours = (int)passed.TotalHours;
        Text = (hasSeconds, hours) switch
        {
            (true, 0) => passed.ToString("m':'ss", CultureInfo.InvariantCulture),
            (true, _) => string.Create(CultureInfo.InvariantCulture, $"{hours}:{passed:mm':'ss}"),
            (_, 0) => $"{passed.Minutes} min",
            _ => string.Create(CultureInfo.InvariantCulture, $"{hours} h {passed.Minutes:00}"),
        };
        TimeSpan step = hasSeconds ? Second : Minute;
        TimeSpan next = step - TimeSpan.FromTicks(passed.Ticks % step.Ticks);
        return CanUndo && _undoEnd - now < next ? _undoEnd - now : next;
    }
}
