using Preau.Core.Link;

namespace Preau.App.Removal;

/// <summary>Ce que le retrait demande au PC.</summary>
internal interface IRemovalMachine
{
    int CountCopies();

    /// <summary>Celles qui attendent dans la corbeille de Gestion.</summary>
    int CountDeletedCopies();

    /// <summary>Range les copies dans Documents et vérifie chaque fichier. Lève une erreur au moindre écart.</summary>
    /// <returns>Le dossier créé.</returns>
    Task<string> KeepCopiesAsync();

    /// <summary>Remet le service en route s'il ne répond plus : lui seul peut lever les blocages.</summary>
    Task EnsureServiceAsync();

    Task<Reply> UndoAsync(UndoStep step);

    /// <summary>Efface le service, les réglages, les raccourcis et le programme.</summary>
    Task RemoveProgramAsync();

    void OpenFolder(string path);

    Task CopyTextAsync(string text);

    void Restart();
}
