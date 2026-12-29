namespace Preau.Core.Copies;

/// <summary>Un fichier de l'élève, avec son chemin dans le dossier de travail.</summary>
public sealed record WorkFile(string FullPath, string RelativePath, DateTimeOffset Modified, long Length);

/// <summary>Un dossier surveillé en plus du Bureau, au cas où l'élève y enregistre par erreur.</summary>
/// <param name="Path">Chemin complet.</param>
/// <param name="Label">Nom du sous-dossier où ces fichiers sont rangés dans les copies.</param>
public sealed record ExtraFolder(string Path, string Label);

/// <summary>Là où l'élève travaille pendant un contrôle : son Bureau, et quelques dossiers par sécurité.</summary>
public sealed class WorkFolder(string path, string blankDocument, params IReadOnlyList<ExtraFolder> extraFolders)
{
    private readonly byte[] _blankHash = FileHash.Compute(blankDocument);
    private readonly long _blankLength = new FileInfo(blankDocument).Length;

    public string Path { get; } = path;

    /// <summary>Le travail à garder : ni raccourci, ni verrou de LibreOffice, ni feuille restée vierge.</summary>
    public IReadOnlyList<WorkFile> ListWork()
    {
        List<WorkFile> files = [];
        AddWork(files, Path, "");
        foreach (ExtraFolder extra in extraFolders)
        {
            AddWork(files, extra.Path, extra.Label);
        }

        return [.. files.OrderBy(f => f.RelativePath, StringComparer.OrdinalIgnoreCase)];
    }

    /// <summary>
    /// Ce que l'élève a écrit depuis l'ouverture. Un sujet copié depuis une clé garde sa date d'origine :
    /// il n'est donc pas proposé quand l'élève rend sa copie.
    /// </summary>
    public IReadOnlyList<WorkFile> ListEditedSince(DateTimeOffset start) => [.. ListWork().Where(f => f.Modified >= start)];

    /// <summary>Dépose une feuille vierge, sans jamais remplacer un fichier.</summary>
    public string EnsureBlankSheet(string name)
    {
        Directory.CreateDirectory(Path);
        string target = System.IO.Path.Combine(Path, name);
        if (!File.Exists(target))
        {
            File.Copy(blankDocument, target);
        }

        return target;
    }

    /// <summary>
    /// Vide le dossier pour le contrôle suivant. Refuse s'il reste un travail qui n'est pas dans
    /// <paramref name="vault"/>.
    /// </summary>
    public void Clear(CopyVault vault, string copyFolder)
    {
        if (ListWork().Count > 0 && !vault.Contains(copyFolder, this))
        {
            throw new InvalidOperationException("Le dossier de travail contient un fichier qui n'est pas encore conservé.");
        }

        EmptyFolder(Path);
        foreach (ExtraFolder extra in extraFolders)
        {
            EmptyFolder(extra.Path);
        }
    }

    private static void EmptyFolder(string path)
    {
        if (!Directory.Exists(path))
        {
            return;
        }

        foreach (FileSystemInfo entry in new DirectoryInfo(path).EnumerateFileSystemInfos())
        {
            if (entry.Name.Equals("desktop.ini", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            // Un lien vers un autre dossier est retiré sans toucher à ce qu'il désigne.
            if (entry is DirectoryInfo { LinkTarget: null } folder)
            {
                folder.Delete(recursive: true);
            }
            else
            {
                entry.Delete();
            }
        }
    }

    private void AddWork(List<WorkFile> files, string folder, string label)
    {
        if (!Directory.Exists(folder))
        {
            return;
        }

        foreach (FileInfo file in new DirectoryInfo(folder).EnumerateFiles("*", Enumeration))
        {
            if (!IsNoise(file.Name) && !IsBlank(file))
            {
                string relative = System.IO.Path.Combine(label, System.IO.Path.GetRelativePath(folder, file.FullName));
                files.Add(new WorkFile(file.FullName, relative, file.LastWriteTimeUtc, file.Length));
            }
        }
    }

    private static EnumerationOptions Enumeration { get; } = new()
    {
        RecurseSubdirectories = true,
        IgnoreInaccessible = true,

        // Le service a tous les droits : suivre un lien ferait copier des fichiers que l'élève ne peut pas lire.
        AttributesToSkip = FileAttributes.ReparsePoint,
    };

    private static bool IsNoise(string name) =>
        name.StartsWith(".~lock.", StringComparison.Ordinal)
        || name.StartsWith("~$", StringComparison.Ordinal)
        || name.EndsWith(".tmp", StringComparison.OrdinalIgnoreCase)
        || name.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase)
        || name.EndsWith(Storage.AtomicFile.TemporarySuffix, StringComparison.OrdinalIgnoreCase)
        || name.Equals("desktop.ini", StringComparison.OrdinalIgnoreCase);

    private bool IsBlank(FileInfo file)
    {
        if (file.Length != _blankLength)
        {
            return false;
        }

        try
        {
            return FileHash.Compute(file.FullName).AsSpan().SequenceEqual(_blankHash);
        }
        catch (IOException)
        {
            return false; // Illisible pour l'instant : dans le doute, on le garde.
        }
    }
}
