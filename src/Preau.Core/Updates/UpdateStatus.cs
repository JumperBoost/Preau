namespace Preau.Core.Updates;

/// <summary>La dernière recherche de mise à jour.</summary>
public sealed record UpdateStatus
{
    public required DateTimeOffset Checked { get; init; }

    /// <summary>Une version plus récente, déjà téléchargée et vérifiée.</summary>
    public string? Ready { get; init; }

    /// <summary>Pourquoi la recherche n'a pas abouti.</summary>
    public string? Problem { get; init; }
}
