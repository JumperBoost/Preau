using System.Globalization;
using Preau.Core.Storage;

namespace Preau.Core.Copies;

public sealed record StoredCopy(string Folder, CopyRecord Record);

/// <summary>Les copies conservées sur le PC, une par séance. Le compte de contrôle n'y a pas accès.</summary>
public sealed class CopyVault(string root)
{
    private const string RecordName = "seance.json";
    private const string FilesName = "Fichiers";

    /// <summary>Réserve un dossier pour une nouvelle séance. Deux séances n'ont jamais le même.</summary>
    public string Create(CopyRecord record)
    {
        string baseName = record.Start.ToString("yyyy-MM-dd HH'h'mm", CultureInfo.InvariantCulture);
        string name = baseName;
        for (int n = 2; Directory.Exists(Path.Combine(root, name)); n++)
        {
            name = $"{baseName} ({n})";
        }

        Directory.CreateDirectory(FilesPath(name));
        WriteRecord(name, record);
        return name;
    }

    public CopyRecord? ReadRecord(string folder) => Store(folder).Read();

    public void WriteRecord(string folder, CopyRecord record) => Store(folder).Write(record);

    /// <summary>Une séance où rien n'a été écrit ne laisse pas de copie vide.</summary>
    public bool DeleteIfEmpty(string folder)
    {
        string files = FilesPath(folder);
        if (Directory.Exists(files) && Directory.EnumerateFiles(files, "*", SearchOption.AllDirectories).Any())
        {
            return false;
        }

        string copy = Path.GetDirectoryName(files)!;
        if (Directory.Exists(copy))
        {
            Directory.Delete(copy, recursive: true);
        }

        return true;
    }

    /// <summary>Met à l'abri ce qui a changé. Sans danger à appeler souvent, même fichier ouvert.</summary>
    public int Save(string folder, WorkFolder work) => FileCopier.CopyChanged(work.ListWork(), FilesPath(folder));

    /// <summary>Compare les contenus, pas seulement les dates : c'est la vérification avant d'effacer.</summary>
    public bool Contains(string folder, WorkFolder work)
    {
        foreach (WorkFile file in work.ListWork())
        {
            string kept = Path.Combine(FilesPath(folder), file.RelativePath);
            if (!File.Exists(kept) || !FileHash.Compute(kept).AsSpan().SequenceEqual(FileHash.Compute(file.FullPath)))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Remet une copie dans le dossier de travail, sans écraser ce que l'élève y a déjà écrit.</summary>
    public int Restore(string folder, WorkFolder work)
    {
        string source = FilesPath(folder);
        HashSet<string> written = [.. work.ListWork().Select(f => f.RelativePath)];
        int restored = 0;
        foreach (string file in Directory.EnumerateFiles(source, "*", SearchOption.AllDirectories))
        {
            string relative = Path.GetRelativePath(source, file);
            string current = Path.Combine(work.Path, relative);
            if (written.Contains(relative))
            {
                if (FileHash.Compute(current).AsSpan().SequenceEqual(FileHash.Compute(file)))
                {
                    continue;
                }

                string renamed = $"{Path.GetFileNameWithoutExtension(relative)} (précédente){Path.GetExtension(relative)}";
                relative = Path.Combine(Path.GetDirectoryName(relative) ?? "", renamed);
            }

            FileCopier.Copy(file, Path.Combine(work.Path, relative));
            restored++;
        }

        return restored;
    }

    /// <summary>Après une panne : remet les fichiers disparus ou abîmés, sans toucher aux autres, qui sont plus récents.</summary>
    public int RestoreMissing(string folder, WorkFolder work)
    {
        string source = FilesPath(folder);
        int restored = 0;
        foreach (string file in Directory.EnumerateFiles(source, "*", SearchOption.AllDirectories))
        {
            FileInfo current = new(Path.Combine(work.Path, Path.GetRelativePath(source, file)));
            if (!current.Exists || (IsDamaged(current) && !IsDamaged(new FileInfo(file))))
            {
                FileCopier.Copy(file, current.FullName);
                restored++;
            }
        }

        return restored;
    }

    /// <summary>Une coupure pendant l'écriture laisse un fichier vide, ou de la bonne taille mais plein de zéros.</summary>
    internal static bool IsDamaged(FileInfo file)
    {
        Span<byte> start = stackalloc byte[16];
        using FileStream stream = FileHash.OpenShared(file.FullName);
        int read = stream.ReadAtLeast(start, start.Length, throwOnEndOfStream: false);
        return start[..read].TrimEnd((byte)0).IsEmpty;
    }

    public IReadOnlyList<StoredCopy> List()
    {
        if (!Directory.Exists(root))
        {
            return [];
        }

        List<StoredCopy> copies = [];
        foreach (string path in Directory.EnumerateDirectories(root))
        {
            string folder = Path.GetFileName(path);
            if (ReadRecord(folder) is { } record)
            {
                copies.Add(new StoredCopy(folder, record));
            }
        }

        return [.. copies.OrderByDescending(c => c.Record.Start)];
    }

    /// <summary>Où sont les fichiers d'une séance.</summary>
    public string FilesPath(string folder)
    {
        if (folder.Length == 0 || folder is "." or ".." || folder != Path.GetFileName(folder) || folder.Contains('\\'))
        {
            throw new ArgumentException("Nom de dossier de copie refusé.", nameof(folder));
        }

        return Path.Combine(root, folder, FilesName);
    }

    private JsonStore<CopyRecord> Store(string folder) =>
        new(Path.Combine(Path.GetDirectoryName(FilesPath(folder))!, RecordName), PreauJsonContext.Default.CopyRecord);
}
