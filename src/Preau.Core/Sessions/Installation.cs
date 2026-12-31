namespace Preau.Core.Sessions;

/// <summary>Ce que le service retient du compte de contrôle.</summary>
public sealed record Installation
{
    public required string AccountName { get; init; }

    public required string AccountSid { get; init; }

    /// <summary>Le compte avait été supprimé et Préau l'a refait, sans mot de passe. Null dès qu'un mot de passe est choisi.</summary>
    public DateTimeOffset? Recreated { get; init; }

    /// <summary>Dernier mode réglé dans le filtre : c'est souvent le prochain.</summary>
    public string? LastModeId { get; init; }

    /// <summary>Version de Windows à la dernière vérification.</summary>
    public string? CheckedWindows { get; init; }

    /// <summary>Le dernier problème montré. Le même n'est pas annoncé deux fois.</summary>
    public string? LastNotice { get; init; }
}
