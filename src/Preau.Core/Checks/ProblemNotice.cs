namespace Preau.Core.Checks;

/// <summary>Ce que Préau dit de lui-même quand sa vérification trouve un problème, hors des contrôles.</summary>
public sealed record ProblemNotice(string Title, string Text)
{
    /// <summary>Une aide jamais installée n'est pas une panne : Gestion la montre déjà.</summary>
    public static ProblemNotice? From(HealthReport report)
    {
        CheckItem[] broken = [.. report.Items.Where(i => i.State is CheckState.Blocked or CheckState.Failed)];
        return broken.Length switch
        {
            0 => null,
            1 => new($"{broken[0].Name} ne marche plus dans les contrôles", "Windows a sans doute changé. Le reste fonctionne."),
            _ => new($"{broken.Length} choses à revoir avant le prochain contrôle", string.Join(", ", broken.Select(i => i.Name))),
        };
    }
}
