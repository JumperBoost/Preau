using Preau.Core.Checks;
using Preau.Core.Sessions;
using Preau.Core.Settings;
using Preau.Core.Updates;

namespace Preau.Core.Link;

public enum RequestKind
{
    /// <summary>Où en est la séance. Ouvert à tous les comptes du PC.</summary>
    Status,

    /// <summary>
    /// Montre le compte de contrôle sur l'écran de connexion, le temps de l'ouvrir. <see cref="Request.StudentId"/> dit qui va
    /// sans doute s'en servir. Ouvert à tous les comptes.
    /// </summary>
    ShowAccount,

    /// <summary>Un écran de Préau vient de planter : le service le note dans son journal. Ouvert à tous les comptes.</summary>
    ReportCrash,

    // Réservé à l'élève, depuis son compte habituel et pour ses propres affaires, et aux administrateurs.
    SetPreferences,

    /// <summary>Met une copie à la corbeille.</summary>
    DeleteCopy,

    /// <summary>Sort une copie de la corbeille.</summary>
    RestoreCopy,

    /// <summary>Une copie choisie après coup vient d'être relue sur une clé.</summary>
    CopyDelivered,

    // Réservé au compte de contrôle.
    Start,
    Save,
    Delivered,
    Close,

    /// <summary>Remet le chronomètre à zéro, ou annule cette remise à zéro.</summary>
    SetClock,

    // Réservé à un administrateur.
    CreateAccount,
    SetPassword,

    /// <summary>Efface pour de bon une copie de la corbeille.</summary>
    EraseCopy,
    ReloadSettings,
    Check,

    /// <summary>Télécharge et installe LibreOffice ou une aide, sans attendre la fin. <see cref="Reply.Installing"/> dit où ça en est.</summary>
    Install,

    /// <summary>Une aide vient d'être ajoutée : LibreOffice est préparé et vérifié en arrière-plan, sans attendre la fin.</summary>
    CheckSoon,

    /// <summary>Cherche une mise à jour tout de suite, et la télécharge.</summary>
    Update,

    /// <summary>
    /// Ouvre une page dans le navigateur de la personne devant l'écran. Gestion a pu être ouverte dans sa session avec le mot
    /// de passe d'un administrateur, et le navigateur de cet administrateur n'y montrerait qu'une page blanche.
    /// </summary>
    OpenPage,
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

    public string? StudentId { get; init; }

    public Preferences? Preferences { get; init; }

    /// <summary>Le dossier d'une copie de <see cref="StudentId"/>.</summary>
    public string? CopyFolder { get; init; }

    /// <summary>Avec <see cref="RequestKind.SetClock"/> : l'instant où le chronomètre était à zéro.</summary>
    public DateTimeOffset? ClockStart { get; init; }

    /// <summary>Avec <see cref="RequestKind.CreateAccount"/> : le compte Windows de l'élève. Vide pour le choisir plus tard, null pour laisser faire Préau.</summary>
    public string? StudentAccount { get; init; }

    /// <summary>L'erreur qui a fermé un écran de Préau.</summary>
    public string? Crash { get; init; }

    /// <summary>Avec <see cref="RequestKind.Status"/>, depuis le compte de contrôle : les programmes qui montrent une fenêtre.</summary>
    public IReadOnlyList<int>? Windows { get; init; }

    /// <summary>Avec <see cref="RequestKind.OpenPage"/> : un site, ou une page de l'aide. Voir <see cref="PageAddress"/>.</summary>
    public string? Address { get; init; }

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

    /// <summary>L'élève qui vient de demander à passer un contrôle depuis son compte habituel.</summary>
    public string? ExpectedStudentId { get; init; }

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
