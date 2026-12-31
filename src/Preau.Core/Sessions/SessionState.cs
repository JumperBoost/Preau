using Preau.Core.Settings;

namespace Preau.Core.Sessions;

/// <summary>Ce que Préau retient d'une session pour s'y retrouver après une panne.</summary>
public sealed record SessionState
{
    /// <summary>Absent d'une séance de la version 0.1.0, qui n'avait qu'un élève.</summary>
    public string StudentId { get; set; } = Student.FirstId;

    public required DateTimeOffset Start { get; init; }

    /// <summary>L'instant où le chronomètre a commencé, ou a été remis à zéro. Il compte aussi pendant une panne.</summary>
    public DateTimeOffset? ClockStart { get; init; }

    public required DateTimeOffset LastActivity { get; init; }

    /// <summary>Quand l'élève a écrit dans un fichier pour la dernière fois. Null si la feuille est restée vide.</summary>
    public DateTimeOffset? LastSave { get; init; }

    /// <summary>Dossier de la séance dans les copies conservées.</summary>
    public required string CopyFolder { get; init; }

    public required string ModeId { get; init; }

    /// <summary>La session Windows où la séance se déroule : elle distingue un service relancé d'un PC rallumé.</summary>
    public string? WindowsSession { get; init; }

    /// <summary>Vrai tant que la fermeture n'a pas été vue : après une panne, il reste vrai.</summary>
    public bool IsOpen { get; init; }
}
