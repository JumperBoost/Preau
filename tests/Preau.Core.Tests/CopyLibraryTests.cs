using Preau.Core.Copies;
using Preau.Core.Settings;

namespace Preau.Core.Tests;

public sealed class CopyLibraryTests : IDisposable
{
    private static readonly DateTimeOffset Start = new(2026, 12, 30, 10, 15, 0, TimeSpan.Zero);

    private readonly TemporaryFolder _folder = new();
    private readonly Clock _clock = new();
    private readonly List<string> _moved = [];
    private readonly CopyLibrary _copies;

    public CopyLibraryTests() => _copies = new CopyLibrary(new PreauPaths(_folder.Path, ""), _clock, _moved.Add);

    public void Dispose() => _folder.Dispose();

    [Fact]
    public void A_deleted_copy_can_come_back_for_a_month()
    {
        string folder = Add("eleve-1", "réponse");
        Add("eleve-2", "autre");

        _copies.Delete("eleve-1", folder);

        Assert.Equal(["eleve-2"], _copies.List(["eleve-1", "eleve-2"]).Select(c => c.StudentId));
        StoredCopy deleted = Assert.Single(_copies.ListDeleted());
        Assert.Equal(("eleve-1", _clock.Now), (deleted.StudentId, deleted.Record.Deleted));

        // Une nouvelle copie a pris le même nom entre-temps.
        Assert.Equal(folder, Add("eleve-1", "nouvelle"));
        _copies.Restore("eleve-1", deleted.Folder);
        Assert.Empty(_copies.ListDeleted());
        Assert.All(_copies.List(["eleve-1"]), c => Assert.Null(c.Record.Deleted));
        Assert.Equal(["nouvelle", "réponse"], _copies.List(["eleve-1"]).Select(Read).Order(StringComparer.Ordinal));
        Assert.Equal(["Corbeille", "Copies"], _moved.Select(m => Path.GetFileName(Path.GetDirectoryName(Path.GetDirectoryName(m)))));
    }

    [Fact]
    public void A_forgotten_student_keeps_an_identifier_nobody_else_gets()
    {
        _folder.Write("Copies/eleve-4/2026-12-30 10h15/seance.json", "{}");
        _folder.Write("Corbeille/eleve-7/2026-12-30 10h15/seance.json", "{}");
        _folder.Write("Copies/autre/rien.txt", "");
        Assert.Equal(["eleve-4", "eleve-7"], new CopyLibrary(new PreauPaths(_folder.Path, ""), TimeProvider.System).ListStudents().Order());
        Assert.Equal("eleve-8", Student.CreateId(["eleve-4", "eleve-7"]));
    }

    [Fact]
    public void The_trash_empties_itself_after_a_month()
    {
        _copies.Delete("eleve-1", Add("eleve-1", "vieille"));
        _clock.Now += TimeSpan.FromDays(20);
        _copies.Delete("eleve-1", Add("eleve-1", "récente"));

        Assert.Equal(0, _copies.EmptyTrash());
        _clock.Now += TimeSpan.FromDays(11);
        Assert.Equal(1, _copies.EmptyTrash());
        Assert.Single(_copies.ListDeleted());
    }

    [Fact]
    public void Only_a_copy_already_in_the_trash_can_be_erased()
    {
        string folder = Add("eleve-1", "réponse");
        Assert.Throws<DirectoryNotFoundException>(() => _copies.Erase("eleve-1", folder));
        Assert.Single(_copies.List(["eleve-1"]));

        _copies.Delete("eleve-1", folder);
        _copies.Delete("eleve-2", Add("eleve-2", "autre"));
        Assert.Throws<ArgumentException>(() => _copies.Erase("eleve-1", "../eleve-2/" + folder));
        _copies.Erase("eleve-1", folder);

        Assert.Empty(_copies.ListDeleted(["eleve-1"]));
        Assert.Single(_copies.ListDeleted(["eleve-2"]));
        Assert.False(Directory.Exists(Path.Combine(_folder.Path, "Corbeille", "eleve-1", folder)));
    }

    [Theory]
    [InlineData("eleve-1", "../eleve-2/2026")]
    [InlineData("eleve-1", "..")]
    [InlineData("../Copies/eleve-1", "2026-12-30 10h15")]
    [InlineData("eleve-01", "2026-12-30 10h15")]
    public void A_request_cannot_reach_someone_else(string student, string folder)
    {
        Add("eleve-1", "réponse");
        Assert.ThrowsAny<Exception>(() => _copies.Delete(student, folder));
        Assert.Empty(_copies.ListDeleted());
        Assert.Single(_copies.List(["eleve-1"]));
    }

    [Fact]
    public void Leaving_the_pc_takes_every_copy_and_never_mixes_with_an_older_folder()
    {
        string folder = Add("eleve-1", "un");
        string documents = _folder.Sub("documents");
        Student[] students = [new() { Id = "eleve-1", Name = "Camille" }, new() { Id = "eleve-2" }];
        string first = CopyExport.Run(_copies, students, documents);
        Assert.Equal("un", File.ReadAllText(Path.Combine(first, folder, "Ma copie.odt")));

        Add("eleve-2", "deux");
        string second = CopyExport.Run(_copies, students, documents);
        Assert.NotEqual(first, second);
        Assert.Equal("un", File.ReadAllText(Path.Combine(second, "Camille", folder, "Ma copie.odt")));
        Assert.Equal("deux", File.ReadAllText(Path.Combine(second, "Élève 2", folder, "Ma copie.odt")));

        _copies.Delete("eleve-2", folder);
        string third = CopyExport.Run(_copies, students, documents);
        Assert.Equal("deux", File.ReadAllText(Path.Combine(third, "Corbeille", "Élève 2", folder, "Ma copie.odt")));
    }

    private string Add(string student, string text)
    {
        CopyVault vault = _copies.Of(student);
        string folder = vault.Create(new CopyRecord { Start = Start, ModeName = "Contrôle" });
        File.WriteAllText(Path.Combine(vault.FilesPath(folder), "Ma copie.odt"), text);
        return folder;
    }

    private string Read(StoredCopy copy) => File.ReadAllText(Path.Combine(_copies.Of(copy.StudentId).FilesPath(copy.Folder), "Ma copie.odt"));

    private sealed class Clock : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = Start;

        public override TimeZoneInfo LocalTimeZone => TimeZoneInfo.Utc;

        public override DateTimeOffset GetUtcNow() => Now;
    }
}
