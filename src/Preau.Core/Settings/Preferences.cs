namespace Preau.Core.Settings;

/// <summary>Ce que montre le chronomètre de l'étiquette.</summary>
public enum ClockDisplay
{
    Minutes,
    MinutesAndSeconds,
    Hidden,
}

/// <summary>Les choix d'un élève. Ils le suivent dans sa session et pendant un contrôle.</summary>
public sealed record Preferences
{
    /// <summary>Null : comme le réglage de Gestion.</summary>
    public Appearance? Appearance { get; set; }

    public ClockDisplay Clock { get; set; }
}
