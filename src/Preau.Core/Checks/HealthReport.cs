using System.Globalization;
using System.Text;

namespace Preau.Core.Checks;

public enum CheckState
{
    Ok,

    /// <summary>À installer.</summary>
    Missing,

    /// <summary>Installé, mais Windows refuse de l'ouvrir dans le compte de contrôle.</summary>
    Blocked,

    /// <summary>Devrait être bloqué, mais s'ouvre. Préau le fermera lui-même.</summary>
    Open,

    Failed,
}

/// <summary>Les vérifications qui ne portent pas sur un logiciel.</summary>
public static class CheckIds
{
    public const string Internet = "internet";
    public const string Copies = "copies";
}

/// <param name="Id">Nom stable : l'aide, le logiciel ou la partie de Préau.</param>
/// <param name="AidId">L'aide concernée, s'il y en a une.</param>
public sealed record CheckItem(string Id, string Name, CheckState State, string? AidId = null, string? Detail = null);

/// <summary>Ce que Préau a vérifié tout seul, avec les droits du compte de contrôle.</summary>
public sealed record HealthReport
{
    public required DateTimeOffset Time { get; init; }

    public required string WindowsVersion { get; init; }

    public required string PreauVersion { get; init; }

    public required int SoftwareVersion { get; init; }

    public required IReadOnlyList<CheckItem> Items { get; init; }

    /// <summary>À refaire chaque jour, et dès que Windows ou Préau a changé : les profils de LibreOffice sont refaits en même temps.</summary>
    public bool IsOutdated(string windowsVersion, string preauVersion, DateTimeOffset now) =>
        WindowsVersion != windowsVersion || PreauVersion != preauVersion || now - Time > TimeSpan.FromHours(20);

    public bool IsReady => Items.All(i => i.State == CheckState.Ok);

    /// <summary>Texte du bouton « Copier le rapport ». Ne contient ni nom, ni chemin personnel.</summary>
    public string ToText()
    {
        StringBuilder text = new();
        text.AppendLine(CultureInfo.InvariantCulture, $"Préau {PreauVersion}, liste des logiciels n° {SoftwareVersion}");
        text.AppendLine(CultureInfo.InvariantCulture, $"Windows {WindowsVersion}");
        text.AppendLine(CultureInfo.InvariantCulture, $"Vérifié le {Time:yyyy-MM-dd HH:mm}");
        foreach (CheckItem item in Items)
        {
            text.AppendLine(CultureInfo.InvariantCulture, $"{Label(item.State),-10} {item.Name}{(item.Detail is null ? "" : $" : {item.Detail}")}");
        }

        return text.ToString();
    }

    private static string Label(CheckState state) => state switch
    {
        CheckState.Ok => "OK",
        CheckState.Missing => "ABSENT",
        CheckState.Blocked => "BLOQUÉ",
        CheckState.Open => "OUVERT",
        _ => "ÉCHEC",
    };
}
