using System.Text;

namespace Preau.Core.Copies;

/// <summary>Noms de fichiers acceptés par Windows, quelle que soit la saisie.</summary>
public static class SafeName
{
    private const int MaxLength = 80;
    private const string Forbidden = "<>:\"/\\|?*";

    private static readonly string[] Reserved =
    [
        "CON", "PRN", "AUX", "NUL",
        "COM1", "COM2", "COM3", "COM4", "COM5", "COM6", "COM7", "COM8", "COM9",
        "LPT1", "LPT2", "LPT3", "LPT4", "LPT5", "LPT6", "LPT7", "LPT8", "LPT9",
    ];

    public static string From(string text, string fallback)
    {
        StringBuilder builder = new(text.Length);
        foreach (char c in text.Normalize(NormalizationForm.FormC))
        {
            builder.Append(char.IsControl(c) || Forbidden.Contains(c) ? ' ' : c);
        }

        string name = string.Join(' ', builder.ToString().Split(' ', StringSplitOptions.RemoveEmptyEntries));
        if (name.Length > MaxLength)
        {
            name = name[..MaxLength];
        }

        // Windows retire lui-même les points et espaces de fin : autant ne pas en laisser.
        name = name.TrimEnd('.', ' ');
        bool reserved = Reserved.Contains(name.Split('.')[0].Trim(), StringComparer.OrdinalIgnoreCase);
        return name.Length == 0 || reserved ? fallback : name;
    }
}
