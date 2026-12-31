using Preau.Core.Checks;
using Preau.Core.Sessions;
using Preau.Core.Settings;
using Preau.Core.Updates;

namespace Preau.Core.Link;

public enum RequestKind
{
    /// <summary>Où en est la séance. Ouvert à tous les comptes du PC.</summary>
    Status,

    /// <summary>Montre le compte de contrôle sur l'écran de connexion, le temps de l'ouvrir. Ouvert à tous les comptes.</summary>
    ShowAccount,

    /// <summary>Police, espacement et thème des écrans de Préau. Ouvert à tous les comptes, sauf pendant un contrôle.</summary>
    SetAppearance,

    /// <summary>Un écran de Préau vient de planter : le service le note dans son journal. Ouvert à tous les comptes.</summary>
    ReportCrash,

    // Réservé au compte de contrôle.
    Start,
    Save,
    Delivered,
    Close,

    // Réservé à un administrateur.
    CreateAccount,
    SetPassword,
    ReloadSettings,
    Check,

    /// <summary>Télécharge et installe LibreOffice ou une aide, sans attendre la fin. <see cref="Reply.Installing"/> dit où ça en est.</summary>
    Install,

    /// <summary>Une aide vient d'être ajoutée : LibreOffice est préparé et vérifié en arrière-plan, sans attendre la fin.</summary>
    CheckSoon,

    /// <summary>Cherche une mise à jour tout de suite, et la télécharge.</summary>
    Update,
    Undo,
}

/// <summary>Une demande des écrans au service.</summary>
public sealed record Request
{
    public required RequestKind Kind { get; init; }

    public string? ModeId { get; init; }

    public StartKind Start { get; init; }

    public string? Password { get; init; }

    /// <summary>Ce qu'il faut installer : <see cref="InstallState.Office"/> ou une aide.</summary>
    public string? AidId { get; init; }

    public Appearance? Appearance { get; init; }

    /// <summary>L'erreur qui a fermé un écran de Préau.</summary>
    public string? Crash { get; init; }

    /// <summary>Avec <see cref="RequestKind.Status"/>, depuis le compte de contrôle : les programmes qui montrent une fenêtre.</summary>
    public IReadOnlyList<int>? Windows { get; init; }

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

    /// <summary>Quand Préau a refait le compte de contrôle, supprimé par quelqu'un. Le compte n'a alors plus de mot de passe.</summary>
    public DateTimeOffset? AccountRecreated { get; init; }

    public HealthReport? Report { get; init; }

    public UpdateStatus? Update { get; init; }

    /// <summary>Les installations en cours, et celles qui ont échoué.</summary>
    public IReadOnlyList<InstallState> Installing { get; set; } = [];

    public static Reply Success { get; } = new() { Ok = true };

    public static Reply Failure(string message) => new() { Ok = false, Message = message };
}
