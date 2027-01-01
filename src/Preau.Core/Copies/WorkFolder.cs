using System.IO.Compression;
using Preau.Core.Storage;

namespace Preau.Core.Copies;

/// <summary>Un fichier de l'élève, avec son chemin dans le dossier de travail.</summary>
public sealed record WorkFile(string FullPath, string RelativePath, DateTimeOffset Modified, long Length);

/// <summary>Un dossier surveillé en plus du Bureau, au cas où l'élève y enregistre par erreur.</summary>
/// <param name="Path">Chemin complet.</param>
/// <param name="Label">Nom du sous-dossier où ces fichiers sont rangés dans les copies. Un nom que personne ne donne à un dossier du Bureau.</param>
/// <param name="IsProfile">Le dossier du compte lui-même : ni ses sous-dossiers, ni les fichiers que Windows y range.</param>
public sealed record ExtraFolder(string Path, string Label, bool IsProfile = false);

/// <summary>Là où l'élève travaille pendant un contrôle : son Bureau, et les autres dossiers où un fichier peut finir par erreur.</summary>
public sealed class WorkFolder(string path, string blankDocument, params IReadOnlyList<ExtraFolder> extraFolders)
{
    private const int StartSize = 16;

    private readonly byte[] _blankHash = FileHash.Compute(blankDocument);
    private readonly long _blankLength = new FileInfo(blankDocument).Length;

    public string Path { get; } = path;

    /// <summary>
    /// Le service a tous les droits, et l'élève peut remplacer un dossier par un lien vers les affaires de quelqu'un d'autre.
    /// Le service lit, écrit et efface donc ici au nom de l'élève : Windows lui refuse ce qu'il refuserait à l'élève.
    /// </summary>
    public Action<Action> AsOwner { private get; init; } = action => action();

    /// <summary>Les dossiers d'un compte. Le service et les écrans doivent regarder les mêmes, sinon une copie rendue serait incomplète.</summary>
    /// <param name="profile">« C:\Users\Examen ».</param>
    public static WorkFolder OfAccount(string profile, string blankDocument, Action<Action>? asOwner = null) => new(
        System.IO.Path.Combine(profile, "Desktop"),
        blankDocument,
        new ExtraFolder(System.IO.Path.Combine(profile, "Documents"), "Dans Documents"),
        new ExtraFolder(System.IO.Path.Combine(profile, "Downloads"), "Dans Téléchargements"),
        new ExtraFolder(System.IO.Path.Combine(profile, "Pictures"), "Dans Images"),
        new ExtraFolder(System.IO.Path.Combine(profile, "Music"), "Dans Musique"),
        new ExtraFolder(System.IO.Path.Combine(profile, "Videos"), "Dans Vidéos"),
        new ExtraFolder(profile, "Dans le dossier du compte", IsProfile: true))
    {
        AsOwner = asOwner ?? (action => action()),
    };

    /// <summary>Le travail à garder : ni raccourci, ni verrou de LibreOffice, ni feuille restée vierge.</summary>
    public IReadOnlyList<WorkFile> ListWork()
    {
        List<WorkFile> files = [];
        AsOwner(() =>
        {
            AddWork(files, new ExtraFolder(Path, ""));
            foreach (ExtraFolder extra in extraFolders)
            {
                AddWork(files, extra);
            }
        });

        return [.. files.OrderBy(f => f.RelativePath, StringComparer.OrdinalIgnoreCase)];
    }

    /// <summary>
    /// Ce que l'élève a écrit depuis l'ouverture. Un sujet copié depuis une clé garde sa date d'origine :
    /// il n'est donc pas proposé quand l'élève rend sa copie.
    /// </summary>
    public IReadOnlyList<WorkFile> ListEditedSince(DateTimeOffset start) => [.. ListWork().Where(f => f.Modified >= start)];

    /// <summary>Ouvre un fichier pour le lire, même s'il est ouvert dans LibreOffice.</summary>
    public FileStream Open(WorkFile file)
    {
        FileStream? stream = null;
        AsOwner(() => stream = FileHash.OpenShared(file.FullPath));
        return stream!;
    }

    /// <summary>
    /// Une coupure pendant l'écriture laisse un fichier vide, plein de zéros, ou dont seul le début est bon.
    /// Un document est une archive ZIP : elle se relit en entier, ou elle est abîmée.
    /// </summary>
    public bool IsDamaged(WorkFile file)
    {
        using FileStream stream = Open(file);
        return IsDamaged(stream);
    }

    internal static bool IsDamaged(FileStream stream)
    {
        Span<byte> start = stackalloc byte[StartSize];
        int read = stream.ReadAtLeast(start, start.Length, throwOnEndOfStream: false);
        if (start[..read].TrimEnd((byte)0).IsEmpty)
        {
            return true;
        }

        if (!start.StartsWith("PK\u0003\u0004"u8))
        {
            return false;
        }

        try
        {
            stream.Position = 0;
            using ZipArchive archive = new(stream, ZipArchiveMode.Read, leaveOpen: true);
            foreach (ZipArchiveEntry entry in archive.Entries)
            {
                using Stream content = entry.Open();
                content.CopyTo(Stream.Null);
            }

            return false;
        }
        catch (InvalidDataException)
        {
            return true;
        }
    }

    /// <summary>Remet un fichier à sa place, celle que dit son chemin dans les copies.</summary>
    internal void Write(string relativePath, string source)
    {
        // Ouvert avant d'agir au nom de l'élève, qui n'a pas accès aux copies pendant un contrôle.
        DateTime modified = File.GetLastWriteTimeUtc(source);
        using FileStream input = FileHash.OpenShared(source);
        AsOwner(() =>
        {
            string target = Locate(relativePath);
            for (string? folder = System.IO.Path.GetDirectoryName(target); folder?.Length > Path.Length; folder = System.IO.Path.GetDirectoryName(folder))
            {
                if (IsLink(folder))
                {
                    throw new IOException($"« {folder} » mène ailleurs.");
                }
            }

            FileCopier.Copy(input, target, modified);
        });
    }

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

    /// <summary>Pose un raccourci sur le Bureau. Ce n'est pas du travail : il part quand le dossier est vidé.</summary>
    /// <param name="content">Null pour retirer celui d'un autre mode, resté après une panne.</param>
    public void SetShortcut(string name, byte[]? content)
    {
        string file = System.IO.Path.Combine(Path, string.Join(' ', name.Split(System.IO.Path.GetInvalidFileNameChars())) + ".lnk");
        AsOwner(() =>
        {
            if (content is null)
            {
                File.Delete(file);
            }
            else
            {
                File.WriteAllBytes(file, content);
            }
        });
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

        AsOwner(() =>
        {
            Empty(new ExtraFolder(Path, ""));
            foreach (ExtraFolder extra in extraFolders)
            {
                Empty(extra);
            }
        });
    }

    private string Locate(string relativePath)
    {
        foreach (ExtraFolder extra in extraFolders)
        {
            if (relativePath.StartsWith(extra.Label + System.IO.Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
            {
                return System.IO.Path.Combine(extra.Path, relativePath[(extra.Label.Length + 1)..]);
            }
        }

        return System.IO.Path.Combine(Path, relativePath);
    }

    private static void Empty(ExtraFolder folder)
    {
        if (!Directory.Exists(folder.Path) || IsLink(folder.Path))
        {
            return;
        }

        foreach (FileSystemInfo entry in new DirectoryInfo(folder.Path).EnumerateFileSystemInfos())
        {
            if (entry.Name.Equals("desktop.ini", StringComparison.OrdinalIgnoreCase) || (folder.IsProfile && (entry is DirectoryInfo || BelongsToWindows(entry))))
            {
                continue;
            }

            Delete(entry);
        }
    }

    /// <summary>Un fichier venu d'un CD ou de certaines clés est en lecture seule, et Windows refuserait de l'effacer.</summary>
    private static void Delete(FileSystemInfo entry)
    {
        // Un lien vers un autre dossier est retiré sans toucher à ce qu'il désigne.
        if (entry is DirectoryInfo folder && !IsLink(entry))
        {
            foreach (FileSystemInfo inside in folder.EnumerateFileSystemInfos())
            {
                Delete(inside);
            }
        }

        if (entry.Attributes.HasFlag(FileAttributes.ReadOnly) && !IsLink(entry))
        {
            entry.Attributes &= ~FileAttributes.ReadOnly;
        }

        entry.Delete();
    }

    private void AddWork(List<WorkFile> files, ExtraFolder folder)
    {
        if (!Directory.Exists(folder.Path) || IsLink(folder.Path))
        {
            return;
        }

        foreach (FileInfo file in new DirectoryInfo(folder.Path).EnumerateFiles("*", folder.IsProfile ? TopOnly : Everything))
        {
            if (!IsNoise(file.Name) && !(folder.IsProfile && BelongsToWindows(file)) && !IsBlank(file))
            {
                string relative = System.IO.Path.Combine(folder.Label, System.IO.Path.GetRelativePath(folder.Path, file.FullName));
                files.Add(new WorkFile(file.FullName, relative, file.LastWriteTimeUtc, file.Length));
            }
        }
    }

    private static EnumerationOptions Everything { get; } = new()
    {
        RecurseSubdirectories = true,
        IgnoreInaccessible = true,
        AttributesToSkip = FileAttributes.ReparsePoint,
    };

    private static EnumerationOptions TopOnly { get; } = new() { IgnoreInaccessible = true, AttributesToSkip = FileAttributes.ReparsePoint };

    private static bool IsLink(string path) => IsLink(new DirectoryInfo(path));

    private static bool IsLink(FileSystemInfo entry) => entry.Exists && entry.Attributes.HasFlag(FileAttributes.ReparsePoint);

    /// <summary>NTUSER.DAT et ses journaux, à la racine du compte.</summary>
    private static bool BelongsToWindows(FileSystemInfo entry) =>
        entry.Name.StartsWith("ntuser", StringComparison.OrdinalIgnoreCase) || (entry.Attributes & (FileAttributes.System | FileAttributes.Hidden)) != 0;

    private static bool IsNoise(string name) =>
        name.StartsWith(".~lock.", StringComparison.Ordinal)
        || name.StartsWith("~$", StringComparison.Ordinal)
        || name.EndsWith(".tmp", StringComparison.OrdinalIgnoreCase)
        || name.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase)
        || name.EndsWith(AtomicFile.TemporarySuffix, StringComparison.OrdinalIgnoreCase)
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
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return false; // Illisible pour l'instant : dans le doute, on le garde.
        }
    }
}
