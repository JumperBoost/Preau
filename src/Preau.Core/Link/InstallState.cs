namespace Preau.Core.Link;

public enum InstallStep
{
    /// <summary>Une autre installation passe d'abord.</summary>
    Waiting,

    Downloading,
    Installing,

    /// <summary>Rien n'a changé sur le PC. <see cref="InstallState.Problem"/> dit pourquoi.</summary>
    Failed,
}

/// <summary>Où en est une installation demandée au service. Elle disparaît de la réponse quand elle a réussi.</summary>
/// <param name="Id"><see cref="Office"/>, ou l'identifiant d'une aide.</param>
/// <param name="Part">La part téléchargée, de 0 à 1.</param>
public sealed record InstallState(string Id, InstallStep Step, double Part = 0, string? Problem = null)
{
    public const string Office = "libreoffice";

    public bool IsRunning => Step != InstallStep.Failed;

    public string Describe() => Step switch
    {
        InstallStep.Waiting => "En attente",
        InstallStep.Downloading => $"Téléchargement, {(int)(Part * 100)} %",
        InstallStep.Installing => "Installation, une minute ou deux",
        _ => Problem ?? "L'installation n'a pas abouti",
    };
}
