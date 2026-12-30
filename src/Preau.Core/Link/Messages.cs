using Preau.Core.Checks;
using Preau.Core.Sessions;

namespace Preau.Core.Link;

public enum RequestKind
{
    /// <summary>Où en est la séance. Ouvert à tous les comptes du PC.</summary>
    Status,

    // Réservé au compte de contrôle.
    Start,
    Save,
    Delivered,
    Close,

    // Réservé à un administrateur.
    CreateAccount,
    ReloadSettings,
    Check,
    Undo,
}

/// <summary>Une demande des écrans au service.</summary>
public sealed record Request
{
    public required RequestKind Kind { get; init; }

    public string? ModeId { get; init; }

    public StartKind Start { get; init; }

    public string? Password { get; init; }

    /// <summary>L'étape du retrait à faire. Les écrans les demandent une par une, pour montrer où on en est.</summary>
    public UndoStep Step { get; init; }
}

/// <summary>Le retrait, dans l'ordre. Le compte vient en dernier : lui seul ne peut pas être refait à l'identique.</summary>
public enum UndoStep
{
    Internet,
    Software,
    Account,
}

public sealed record Reply
{
    public required bool Ok { get; init; }

    /// <summary>Une phrase à montrer si la demande a échoué.</summary>
    public string? Message { get; init; }

    public ExamStatus? Exam { get; init; }

    /// <summary>Le compte de contrôle existe et Préau est prêt à servir.</summary>
    public bool Installed { get; init; }

    public string? AccountName { get; init; }

    public HealthReport? Report { get; init; }

    public static Reply Success { get; } = new() { Ok = true };

    public static Reply Failure(string message) => new() { Ok = false, Message = message };
}
