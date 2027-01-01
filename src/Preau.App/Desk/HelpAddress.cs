using Preau.Core.Settings;

namespace Preau.App.Desk;

/// <summary>L'adresse d'une page de l'aide, avec la police, l'espacement et le thème de la personne. Lue par Aide/aide.js.</summary>
internal static class HelpAddress
{
    /// <param name="manual">« eleve » ou « gestion ».</param>
    /// <param name="page">Null : la première.</param>
    public static string Write(string manual, string? page, Appearance look) =>
        $"{manual}.html?font={look.Font}&theme={look.Theme}{(look.SpacedText ? "&spaced" : "")}{(page is null ? "" : "#" + page)}";
}
