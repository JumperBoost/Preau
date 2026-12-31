namespace Preau.App.Kit;

internal enum KitAction
{
    None,

    /// <summary>Préau télécharge et installe.</summary>
    Install,

    /// <summary>L'administrateur a déjà le fichier.</summary>
    ChooseFile,

    /// <summary>Seul Windows peut l'ajouter.</summary>
    OpenSettings,

    /// <summary>L'administrateur l'installe depuis le site de l'éditeur.</summary>
    OpenSite,
}

/// <summary>Une chose de la trousse : LibreOffice, une extension ou la voix de Windows.</summary>
internal sealed record KitEntry(string Id, string Name, string Description, bool IsReady, KitAction Action)
{
    /// <summary>Déjà en train de s'installer, demandé avant l'ouverture de cet écran.</summary>
    public bool IsInstalling { get; init; }
}

/// <summary>Ce qui sert pendant un contrôle, installé ou à installer.</summary>
internal interface IKit
{
    Task<IReadOnlyList<KitEntry>> ListAsync();

    /// <param name="progress">Ce qui se passe, en quelques mots.</param>
    Task InstallAsync(string id, IProgress<string> progress);

    /// <returns>Null si l'administrateur n'a rien choisi.</returns>
    Task<string?> ChooseFileAsync();

    Task ImportAsync(string id, string file);

    void OpenSettings();
}
