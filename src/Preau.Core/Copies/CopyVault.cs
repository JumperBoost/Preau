using System.Globalization;
using Preau.Core.Storage;

namespace Preau.Core.Copies;

/// <param name="Folder">Le nom du dossier de la séance.</param>
/// <param name="StudentId">À qui elle est.</param>
public sealed record StoredCopy(string Folder, CopyRecord Record, string StudentId);

/// <summary>Les copies d'un élève, une par séance. Le compte de contrôle n'y a pas accès.</summary>
/// <param name="root">Son dossier, au nom de son identifiant.</param>
public sealed class CopyVault(string root)
{
    internal const string RecordName = "seance.json";
    private const string FilesName = "Fichiers";

    /// <summary>Réserve un dossier pour une nouvelle séance. Deux séances n'ont jamais le même.</summary>
    public string Create(CopyRecord record)
    {
        string name = ChooseName(root, record.Start.ToString("yyyy-MM-dd HH'h'mm", CultureInfo.InvariantCulture));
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

        string copy = FolderPath(folder);
        if (Directory.Exists(copy))
        {
            Directory.Delete(copy, recursive: true);
        }

        return true;
    }

    /// <summary>Vrai si un fichier gardé a été écrit depuis l'ouverture. Un sujet copié depuis une clé garde sa date d'origine.</summary>
    public bool HasWorkSince(string folder, DateTimeOffset start) =>
        Directory.EnumerateFiles(FilesPath(folder), "*", SearchOption.AllDirectories).Any(f => File.GetLastWriteTimeUtc(f) >= start.UtcDateTime);

    /// <summary>Met à l'abri ce qui a changé. Sans danger à appeler souvent, même fichier ouvert.</summary>
    /// <param name="isForced">Recopie tout, même ce qui a la bonne taille et la bonne date.</param>
    public int Save(string folder, WorkFolder work, bool isForced = false) =>
        FileCopier.CopyChanged(work.ListWork(), FilesPath(folder), isForced ? null : TimeSpan.Zero, work.Open);

    /// <summary>Compare les contenus, pas seulement les dates : c'est la vérification avant d'effacer.</summary>
    public bool Contains(string folder, WorkFolder work)
    {
        foreach (WorkFile file in work.ListWork())
        {
            string kept = Path.Combine(FilesPath(folder), file.RelativePath);
            if (!File.Exists(kept) || !HasSameContent(kept, file, work))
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
        Dictionary<string, WorkFile> written = work.ListWork().ToDictionary(f => f.RelativePath, StringComparer.OrdinalIgnoreCase);
        int restored = 0;
        foreach (string file in Directory.EnumerateFiles(source, "*", SearchOption.AllDirectories))
        {
            string relative = Path.GetRelativePath(source, file);
            if (written.TryGetValue(relative, out WorkFile? current))
            {
                if (HasSameContent(file, current, work))
                {
                    continue;
                }

                string renamed = $"{Path.GetFileNameWithoutExtension(relative)} (précédente){Path.GetExtension(relative)}";
                relative = Path.Combine(Path.GetDirectoryName(relative) ?? "", renamed);
            }

            work.Write(relative, file);
            restored++;
        }

        return restored;
    }

    /// <summary>Après une panne : remet les fichiers disparus, abîmés, ou revenus à une version d'avant. Les autres sont plus récents.</summary>
    public int RestoreMissing(string folder, WorkFolder work)
    {
        string source = FilesPath(folder);
        Dictionary<string, WorkFile> present = work.ListWork().ToDictionary(f => f.RelativePath, StringComparer.OrdinalIgnoreCase);
        int restored = 0;
        foreach (string file in Directory.EnumerateFiles(source, "*", SearchOption.AllDirectories))
        {
            string relative = Path.GetRelativePath(source, file);
            if (!present.TryGetValue(relative, out WorkFile? current)
                || File.GetLastWriteTimeUtc(file) > current.Modified.UtcDateTime
                || (work.IsDamaged(current) && !IsDamaged(file)))
            {
                work.Write(relative, file);
                restored++;
            }
        }

        return restored;
    }

    private static bool IsDamaged(string file)
    {
        using FileStream stream = FileHash.OpenShared(file);
        return WorkFolder.IsDamaged(stream);
    }

    private static bool HasSameContent(string kept, WorkFile file, WorkFolder work)
    {
        using FileStream stream = work.Open(file);
        return FileHash.Compute(kept).AsSpan().SequenceEqual(FileHash.Compute(stream));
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
                copies.Add(new StoredCopy(folder, record, Path.GetFileName(root)));
            }
        }

        return [.. copies.OrderByDescending(c => c.Record.Start)];
    }

    /// <summary>Où sont les fichiers d'une séance.</summary>
    public string FilesPath(string folder) => Path.Combine(FolderPath(folder), FilesName);

    /// <summary>Le dossier d'une séance. Le nom peut venir d'une demande : il ne sort jamais du dossier de l'élève.</summary>
    internal string FolderPath(string folder)
    {
        if (folder.Length == 0 || folder is "." or ".." || folder != Path.GetFileName(folder) || folder.Contains('\\'))
        {
            throw new ArgumentException("Nom de dossier de copie refusé.", nameof(folder));
        }

        return Path.Combine(root, folder);
    }

    /// <summary>Un nom libre pour cette séance dans un autre dossier.</summary>
    internal static string ChooseName(string root, string wanted)
    {
        string name = wanted;
        for (int n = 2; Directory.Exists(Path.Combine(root, name)); n++)
        {
            name = $"{wanted} ({n})";
        }

        return name;
    }

    private JsonStore<CopyRecord> Store(string folder) =>
        new(Path.Combine(FolderPath(folder), RecordName), PreauJsonContext.Default.CopyRecord);
}
