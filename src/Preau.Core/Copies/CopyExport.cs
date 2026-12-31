using Preau.Core.Settings;

namespace Preau.Core.Copies;

/// <summary>Sort toutes les copies du PC de Préau, dans un dossier ordinaire, avant de le retirer.</summary>
public static class CopyExport
{
    public const string FolderName = "Copies Préau";
    public const string TrashName = "Corbeille";

    /// <summary>
    /// Copie et relit chaque fichier. Une erreur arrête tout : les originaux ne sont jamais touchés.
    /// S'il y a plusieurs élèves, chacun a son dossier. Celles de la corbeille sont à part : Gestion a promis de les garder un mois.
    /// </summary>
    /// <returns>Le dossier créé.</returns>
    public static string Run(CopyLibrary library, IReadOnlyList<Student> students, string documents)
    {
        string folder = Path.Combine(documents, FolderName);
        for (int n = 2; Directory.Exists(folder); n++)
        {
            folder = Path.Combine(documents, $"{FolderName} ({n})");
        }

        Directory.CreateDirectory(folder);
        (StoredCopy Copy, CopyVault Vault, string Place)[] copies =
        [
            .. library.List(students.Select(s => s.Id)).Select(c => (c, library.Of(c.StudentId), "")),
            .. library.ListDeleted().Select(c => (c, library.DeletedOf(c.StudentId), TrashName)),
        ];
        bool isShared = copies.DistinctBy(c => c.Copy.StudentId).Count() > 1;
        foreach ((StoredCopy copy, CopyVault vault, string place) in copies)
        {
            string source = vault.FilesPath(copy.Folder);
            string owner = isShared ? NameFolder(students.First(s => s.Id == copy.StudentId), students) : "";
            string target = Path.Combine(folder, place, owner, copy.Folder);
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

    /// <summary>Son nom, avec son identifiant si un autre élève porte le même.</summary>
    private static string NameFolder(Student student, IReadOnlyList<Student> students)
    {
        string name = SafeName.From(student.Label, student.Id);
        return students.Count(s => SafeName.From(s.Label, s.Id).Equals(name, StringComparison.OrdinalIgnoreCase)) == 1 ? name : $"{name} ({student.Id})";
    }
}
