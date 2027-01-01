namespace Preau.Core.Link;

/// <summary>Ce que le service accepte d'ouvrir dans la session de quelqu'un : un site, ou l'aide livrée avec Préau.</summary>
public static class PageAddress
{
    /// <param name="help">Le dossier de l'aide.</param>
    /// <returns>L'adresse, sans rien qui puisse passer pour une option du navigateur. Null si elle est refusée.</returns>
    public static string? Check(string? address, string help) =>
        Uri.TryCreate(address, UriKind.Absolute, out Uri? page)
            && (page.Scheme == Uri.UriSchemeHttps || page.AbsoluteUri.StartsWith(new Uri(help).AbsoluteUri + "/", StringComparison.OrdinalIgnoreCase))
            ? page.AbsoluteUri
            : null;
}
