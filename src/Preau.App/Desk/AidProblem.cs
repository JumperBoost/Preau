using Preau.Core.Checks;
using Preau.Core.Settings;

namespace Preau.App.Desk;

/// <summary>Pourquoi un mode porte un « ! » : ce qui manque, ce que ça change, et le bouton qui y mène.</summary>
/// <param name="IsMissing">À installer depuis la trousse. Sinon, Windows le bloque.</param>
internal sealed record AidProblem(string Title, string Text, bool IsMissing)
{
    public static IReadOnlyList<AidProblem> List(HealthReport? report, PreauSettings settings) =>
    [
        .. (report?.Items ?? []).Where(i => IsLibreOffice(i) || (i.State != CheckState.Ok && i.AidId is not null)).Select(i =>
        {
            string[] modes = [.. settings.Modes.Where(m => i.AidId is { } id && m.Allows(id)).Select(m => m.Name)];
            bool isMissing = i.State == CheckState.Missing;
            return new AidProblem(
                isMissing ? $"{i.Name} n'est pas installé" : $"{i.Name} ne s'ouvre pas",
                IsLibreOffice(i) ? "Aucune feuille ne peut s'ouvrir, dans aucun mode."
                    : modes.Length == 0 ? "Aucun mode ne s'en sert."
                    : $"Il manque en mode {string.Join(" et ", modes)}. Le reste fonctionne.",
                isMissing);
        }),
    ];

    /// <summary>Le seul logiciel dont l'absence empêche un contrôle.</summary>
    public static bool IsLibreOffice(CheckItem item) => item is { State: CheckState.Missing, AidId: null };
}
