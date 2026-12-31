using Preau.Core.Settings;

namespace Preau.Core.Copies;

/// <summary>Les copies de tous les élèves, et la corbeille où une copie supprimée attend un mois.</summary>
/// <param name="onMoved">Appelé avec un dossier qui vient de changer de place : ses droits doivent suivre.</param>
public sealed class CopyLibrary(PreauPaths paths, TimeProvider clock, Action<string>? onMoved = null)
{
    public static readonly TimeSpan TrashDelay = TimeSpan.FromDays(30);

    /// <summary>Tous ceux qui ont eu une copie, même si les réglages ne les connaissent plus.</summary>
    public IReadOnlyList<string> Owners => !Directory.Exists(paths.Copies)
        ? []
        : [.. Directory.EnumerateDirectories(paths.Copies).Select(d => Path.GetFileName(d)).Where(Student.IsId)];

    public CopyVault Of(string studentId) => Open(paths.Copies, studentId);

    /// <summary>Les copies de ces élèves, la plus récente d'abord.</summary>
    public IReadOnlyList<StoredCopy> List(IEnumerable<string> studentIds) =>
        [.. studentIds.SelectMany(id => Of(id).List()).OrderByDescending(c => c.Record.Start)];

    /// <summary>Les dossiers déjà pris, même par un élève qui n'est plus dans les réglages.</summary>
    public IReadOnlyList<string> ListStudents() =>
    [
        .. new[] { paths.Copies, paths.DeletedCopies }.Where(Directory.Exists)
            .SelectMany(Directory.EnumerateDirectories).Select(d => Path.GetFileName(d)).Where(Student.IsId).Distinct(),
    ];

    /// <summary>La dernière copie supprimée d'abord.</summary>
    public IReadOnlyList<StoredCopy> ListDeleted() => !Directory.Exists(paths.DeletedCopies)
        ? []
        : [.. Directory.EnumerateDirectories(paths.DeletedCopies).Where(d => Student.IsId(Path.GetFileName(d))).SelectMany(d => new CopyVault(d).List()).OrderByDescending(c => c.Record.Deleted)];

    public void Delete(string studentId, string folder) => Move(Of(studentId), DeletedOf(studentId), folder, clock.GetLocalNow());

    public void Restore(string studentId, string folder) => Move(DeletedOf(studentId), Of(studentId), folder, null);

    /// <summary>Efface pour de bon ce qui attend depuis trop longtemps.</summary>
    /// <returns>Combien de copies.</returns>
    public int EmptyTrash()
    {
        StoredCopy[] old = [.. ListDeleted().Where(c => clock.GetLocalNow() - c.Record.Deleted > TrashDelay)];
        foreach (StoredCopy copy in old)
        {
            Directory.Delete(DeletedOf(copy.StudentId).FolderPath(copy.Folder), recursive: true);
        }

        return old.Length;
    }

    public CopyVault DeletedOf(string studentId) => Open(paths.DeletedCopies, studentId);

    /// <summary>L'identifiant peut venir d'une demande : il ne désigne jamais un autre dossier.</summary>
    private static CopyVault Open(string root, string studentId) =>
        Student.IsId(studentId) ? new(Path.Combine(root, studentId)) : throw new ArgumentException("Élève inconnu.", nameof(studentId));

    /// <summary>La date est écrite avant le déplacement : une coupure ne laisse jamais une copie sans date dans la corbeille.</summary>
    private void Move(CopyVault from, CopyVault to, string folder, DateTimeOffset? deleted)
    {
        CopyRecord record = from.ReadRecord(folder) ?? throw new DirectoryNotFoundException("Cette copie n'existe plus.");
        string source = from.FolderPath(folder);
        string root = Path.GetDirectoryName(to.FolderPath(folder))!;
        Directory.CreateDirectory(root);
        string target = Path.Combine(root, CopyVault.ChooseName(root, folder));
        from.WriteRecord(folder, record with { Deleted = deleted });
        try
        {
            Directory.Move(source, target);
        }
        catch
        {
            from.WriteRecord(folder, record);
            throw;
        }

        onMoved?.Invoke(target);
    }
}
