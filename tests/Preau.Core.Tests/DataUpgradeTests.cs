using Preau.Core.Copies;
using Preau.Core.Sessions;
using Preau.Core.Settings;
using Preau.Core.Storage;

namespace Preau.Core.Tests;

public sealed class DataUpgradeTests : IDisposable
{
    private readonly TemporaryFolder _folder = new();

    public void Dispose() => _folder.Dispose();

    [Fact]
    public void Everything_from_the_first_version_goes_to_the_first_student()
    {
        PreauPaths paths = new(_folder.Path, "");
        _folder.Write("reglages.json", """{ "schema": 1, "studentName": "Zoé", "resumeMinutes": 60 }""");
        _folder.Write("Copies/2026-12-30 10h15/seance.json", """{ "start": "2026-12-30T10:15:00+01:00", "modeName": "Maths" }""");
        _folder.Write("Copies/2026-12-30 10h15/Fichiers/Ma copie.odt", "réponse");
        _folder.Write("Service/seance.json", """
            { "start": "2026-12-30T10:15:00+01:00", "lastActivity": "2026-12-30T11:00:00+01:00", "copyFolder": "2026-12-30 10h15", "modeId": "maths" }
            """);

        Assert.True(DataUpgrade.Run(paths));
        Assert.False(DataUpgrade.Run(paths));

        PreauSettings settings = new JsonStore<PreauSettings>(paths.Settings, PreauJsonContext.Default.PreauSettings).Read()!;
        Assert.Equal((PreauSettings.CurrentSchema, 60, null), (settings.Schema, settings.ResumeMinutes, settings.StudentName));
        Student student = Assert.Single(settings.ActiveStudents);
        Assert.Equal("Zoé", student.Name);
        CopyVault vault = new CopyLibrary(paths, TimeProvider.System).Of(student.Id);
        StoredCopy copy = Assert.Single(vault.List());
        Assert.Equal((student.Id, "Maths"), (copy.StudentId, copy.Record.ModeName));
        Assert.Equal("réponse", File.ReadAllText(Path.Combine(vault.FilesPath(copy.Folder), "Ma copie.odt")));
        SessionState session = Assert.Single(new SessionStore(paths.Sessions).ReadAll());
        Assert.Equal((student.Id, copy.Folder), (session.StudentId, session.CopyFolder));
    }

    [Fact]
    public void A_copy_that_resists_does_not_stop_the_others()
    {
        PreauPaths paths = new(_folder.Path, "");
        _folder.Write("reglages.json", """{ "schema": 1, "studentName": "Zoé" }""");
        _folder.Write("Copies/2026-12-30 10h15/seance.json", """{ "start": "2026-12-30T10:15:00+01:00", "modeName": "Maths" }""");
        _folder.Write("Copies/eleve-1", "un fichier à la place du dossier");
        List<string> log = [];

        Assert.True(DataUpgrade.Run(paths, log.Add));
        Assert.Single(log);
        Assert.Equal("Zoé", new JsonStore<PreauSettings>(paths.Settings, PreauJsonContext.Default.PreauSettings).Read()!.Students[0].Name);

        File.Delete(Path.Combine(paths.Copies, "eleve-1"));
        Assert.True(DataUpgrade.Run(paths, log.Add));
        Assert.Single(new CopyLibrary(paths, TimeProvider.System).Of(Student.FirstId).List());
    }

    [Fact]
    public void Students_already_known_are_kept()
    {
        PreauSettings older = new() { Schema = 1, StudentName = null, Students = [new() { Id = "eleve-1", Name = "Zoé" }, new() { Id = "eleve-2", Name = "Tom" }] };
        Assert.Equal(["Zoé", "Tom"], older.Upgrade().Students.Select(s => s.Name));
    }

    [Fact]
    public void A_new_pc_has_nothing_to_move()
    {
        Assert.False(DataUpgrade.Run(new PreauPaths(_folder.Path, "")));
        Assert.Empty(Directory.EnumerateFileSystemEntries(_folder.Path));
    }
}
