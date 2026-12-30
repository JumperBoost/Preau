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
}

/// <summary>Une chose de la trousse : LibreOffice, une extension ou la voix de Windows.</summary>
internal sealed record KitEntry(string Id, string Name, string Description, bool IsReady, KitAction Action);

/// <summary>Ce qui sert pendant un contrôle, installé ou à installer.</summary>
internal interface IKit
{
    Task<IReadOnlyList<KitEntry>> ListAsync();

    /// <param name="progress">De 0 à 1.</param>
    Task InstallAsync(string id, IProgress<double> progress);

    /// <returns>Null si l'administrateur n'a rien choisi.</returns>
    Task<string?> ChooseFileAsync();

    Task ImportAsync(string id, string file);

    void OpenSettings();
}
