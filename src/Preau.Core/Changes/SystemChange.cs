namespace Preau.Core.Changes;

public enum ChangeKind
{
    /// <summary>Une valeur du registre. <see cref="SystemChange.Previous"/> garde l'ancienne.</summary>
    RegistryValue,

    /// <summary>Une clé du registre créée par Préau. Elle n'est retirée que si elle est vide.</summary>
    RegistryKey,

    /// <summary>Le démarrage d'un service de Windows.</summary>
    ServiceStart,

    /// <summary>Les règles AppLocker.</summary>
    SoftwareFilter,

    /// <summary>Un endroit du PC fermé au compte de contrôle. La cible est le SID du compte, le nom est le dossier.</summary>
    ClosedPlace,

    /// <summary>Le compte de contrôle, avec son dossier.</summary>
    Account,
}

/// <summary>Un réglage de Windows changé par Préau, avec de quoi le remettre comme avant.</summary>
public sealed record SystemChange
{
    public required ChangeKind Kind { get; init; }

    /// <summary>Clé du registre, service, ou SID du compte.</summary>
    public required string Target { get; init; }

    /// <summary>Nom de la valeur dans la clé du registre, ou dossier fermé.</summary>
    public string? Name { get; init; }

    /// <summary>L'ancienne valeur. Null si rien n'existait.</summary>
    public string? Previous { get; init; }

    public bool ConcernsSameAs(SystemChange other) =>
        Kind == other.Kind
        && Target.Equals(other.Target, StringComparison.OrdinalIgnoreCase)
        && string.Equals(Name, other.Name, StringComparison.OrdinalIgnoreCase);
}
