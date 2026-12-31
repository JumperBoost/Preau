namespace Preau.Core.Copies;

/// <summary>Fiche d'une séance, affichée dans la liste des copies.</summary>
public sealed record CopyRecord
{
    public required DateTimeOffset Start { get; init; }

    public DateTimeOffset? End { get; init; }

    public required string ModeName { get; init; }

    /// <summary>La copie a été relue sans erreur sur une clé.</summary>
    public bool DeliveredToKey { get; init; }

    /// <summary>Il n'y a que le sujet : l'élève n'a rien écrit.</summary>
    public bool IsUnanswered { get; init; }

    /// <summary>Quand elle a été mise à la corbeille.</summary>
    public DateTimeOffset? Deleted { get; init; }
}
