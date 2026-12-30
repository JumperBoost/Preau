namespace Preau.Core.Copies;

/// <summary>Sort toutes les copies du PC de Préau, dans un dossier ordinaire, avant de le retirer.</summary>
public static class CopyExport
{
    public const string FolderName = "Copies Préau";

    /// <summary>Copie et relit chaque fichier. Une erreur arrête tout : les originaux ne sont jamais touchés.</summary>
    /// <returns>Le dossier créé.</returns>
    public static string Run(CopyVault vault, string documents)
    {
        string folder = Path.Combine(documents, FolderName);
        for (int n = 2; Directory.Exists(folder); n++)
        {
            folder = Path.Combine(documents, $"{FolderName} ({n})");
        }

        Directory.CreateDirectory(folder);
        foreach (StoredCopy copy in vault.List())
        {
            string source = vault.FilesPath(copy.Folder);
            string target = Path.Combine(folder, copy.Folder);
            Directory.CreateDirectory(target);
            foreach (string file in Directory.EnumerateFiles(source, "*", SearchOption.AllDirectories))
            {
                string kept = Path.Combine(target, Path.GetRelativePath(source, file));
                FileCopier.Copy(file, kept);
                if (!FileHash.Compute(kept).AsSpan().SequenceEqual(FileHash.Compute(file)))
                {
                    throw new IOException($"{Path.GetFileName(file)} n'a pas été bien copié dans Documents.");
                }
            }
        }

        return folder;
    }
}
