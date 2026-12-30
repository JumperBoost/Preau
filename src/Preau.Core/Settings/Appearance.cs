namespace Preau.Core.Settings;

public enum FontChoice
{
    Luciole,
    OpenDyslexic,
}

public enum ThemeChoice
{
    Light,
    Dark,
    Windows,
}

/// <summary>L'aspect des écrans de Préau. Ne change jamais la copie de l'élève.</summary>
public sealed record Appearance
{
    public FontChoice Font { get; set; }

    /// <summary>Plus d'air entre les lettres et entre les lignes.</summary>
    public bool SpacedText { get; set; }

    public ThemeChoice Theme { get; set; }
}
