namespace Preau.Core.Sessions;

/// <summary>Ce que Préau retient d'une session pour s'y retrouver après une panne.</summary>
public sealed record SessionState
{
    public required DateTimeOffset Start { get; init; }

    public required DateTimeOffset LastActivity { get; init; }

    /// <summary>Dossier de la séance dans les copies conservées.</summary>
    public required string CopyFolder { get; init; }

    public required string ModeId { get; init; }

    /// <summary>Vrai tant que la fermeture n'a pas été vue : après une panne, il reste vrai.</summary>
    public bool IsOpen { get; init; }
}
