using System.Text;
using Preau.Core.Aids;
using Preau.Core.Settings;
using Preau.Core.Storage;

namespace Preau.Core.Tests;

public sealed class SettingsTests : IDisposable
{
    private readonly TemporaryFolder _folder = new();
    private readonly AidCatalog _catalog = AidCatalog.LoadBuiltin();

    public void Dispose() => _folder.Dispose();

    private JsonStore<PreauSettings> Store => new(Path.Combine(_folder.Path, "reglages.json"), PreauJsonContext.Default.PreauSettings);

    [Fact]
    public void Default_settings_are_valid() => Assert.Empty(new PreauSettings().Validate(_catalog));

    [Fact]
    public void Only_maths_has_the_cartable_and_a_calculator_by_default()
    {
        Assert.Equal(["maths"], PreauSettings.DefaultModes.Where(m => m.Allows(AidIds.CartableFantastique)).Select(m => m.Id));
        Assert.Equal(["maths"], PreauSettings.DefaultModes.Where(m => m.Allows(AidIds.Calculator)).Select(m => m.Id));
        Assert.DoesNotContain(PreauSettings.DefaultModes, m => m.Allows(AidIds.GeoGebra)); // Il résout les équations : au professeur de le permettre.
        Assert.Empty(PreauSettings.DefaultModes.Single(m => m.Id == "sans-correcteur").Aids);
    }

    [Fact]
    public void A_mode_tells_the_truth_about_the_calculator()
    {
        ExamMode maths = PreauSettings.DefaultModes.Single(m => m.Id == "maths");
        ExamMode refused = maths with { Aids = [.. maths.Aids.Where(a => a != AidIds.Calculator)] };

        Assert.EndsWith("avec calculatrice", maths.Describe(), StringComparison.Ordinal);
        Assert.EndsWith("sans calculatrice", refused.Describe(), StringComparison.Ordinal);
        Assert.Equal(maths.Describe(), (refused with { Description = refused.Describe(), Aids = maths.Aids }).Describe());
    }

    [Fact]
    public void Cartable_without_spell_checker_is_reported()
    {
        ExamMode mode = new() { Id = "x", Name = "X", Aids = [AidIds.CartableFantastique, AidIds.LireCouleur] };
        Assert.Equal([AidIds.CartableFantastique], mode.FindSpellingLeaks(_catalog).Select(a => a.Id));
        Assert.Empty((mode with { Aids = [AidIds.SpellChecker, AidIds.CartableFantastique] }).FindSpellingLeaks(_catalog));
    }

    [Fact]
    public void Settings_survive_a_round_trip()
    {
        PreauSettings settings = new() { AccountName = "Zoé", Modes = [PreauSettings.DefaultModes[0] with { Name = "Français" }] };
        Store.Write(settings);
        PreauSettings read = Store.Read()!;
        Assert.Equal("Zoé", read.AccountName);
        Assert.Equal("Français", Assert.Single(read.Modes).Name);
        Assert.Equal(settings.Modes[0].Aids, read.Modes[0].Aids);
    }

    [Fact]
    public void Only_a_change_of_aids_or_modes_asks_for_a_new_check()
    {
        PreauSettings settings = new();
        Store.Write(settings with { Students = [new() { Id = Student.FirstId, Name = "Zoé" }], HideAccount = true });
        Assert.True(settings.HasSameModes(Store.Read()!));

        ExamMode[] modes = [settings.Modes[0] with { Aids = [AidIds.SpellChecker] }, .. settings.Modes.Skip(1)];
        Assert.False(settings.HasSameModes(settings with { Modes = modes }));
        Assert.False(settings.HasSameModes(settings with { CustomAids = [_catalog.All.First() with { Id = "ajout" }] }));
    }

    [Fact]
    public void A_damaged_file_falls_back_to_the_previous_one()
    {
        Store.Write(new PreauSettings { AccountName = "Un" });
        Store.Write(new PreauSettings { AccountName = "Deux" });
        _folder.Write("reglages.json", "{ \"accountName\": \"Tro");
        Assert.Equal("Un", Store.Read()!.AccountName);

        Store.Write(new PreauSettings { AccountName = "Quatre" });
        _folder.Write("reglages.json", "");
        Assert.Equal("Un", Store.Read()!.AccountName);
    }

    [Fact]
    public void Students_have_their_own_name_and_account()
    {
        PreauSettings settings = new() { Students = [new() { Id = "eleve-1", AccountSid = "S-1" }, new() { Id = "eleve-2", AccountSid = "S-2", IsRemoved = true }] };
        Assert.Empty(settings.Validate(_catalog));
        Assert.Equal("eleve-1", settings.FindStudentOf("S-1")?.Id);
        Assert.Null(settings.FindStudentOf("S-2"));
        Assert.Null(settings.FindStudentOf(null));
        Assert.Equal("eleve-3", Student.CreateId(settings.Students.Select(s => s.Id)));

        Assert.NotEmpty((settings with { Students = [settings.Students[1]] }).Validate(_catalog));
        Assert.NotEmpty((settings with { Students = [settings.Students[0], settings.Students[0] with { AccountSid = null }] }).Validate(_catalog));
        Assert.NotEmpty((settings with { Students = [settings.Students[0], settings.Students[0] with { Id = "eleve-2" }] }).Validate(_catalog));
        Assert.NotEmpty((settings with { Students = [settings.Students[0] with { Id = "../ailleurs" }] }).Validate(_catalog));
    }

    [Fact]
    public void A_missing_file_reads_as_null() => Assert.Null(Store.Read());

    [Theory]
    [InlineData("%ProgramFiles%/GeoGebra/GeoGebra.exe", true)]
    [InlineData("%ProgramFiles%/GeoGebra 5*/GeoGebra.exe", true)]
    [InlineData(@"%windir%\System32\Magnify.exe", true)]
    [InlineData("%ProgramFiles%/../Users/x/jeu.exe", false)]
    [InlineData("%ProgramFiles%/GeoGebra/lisezmoi.txt", false)]
    [InlineData("C:/Users/x/jeu.exe", false)]
    [InlineData("%ProgramFilesFaux%/jeu.exe", false)]
    public void Only_programs_a_pupil_cannot_replace_are_accepted(string path, bool accepted) =>
        Assert.Equal(accepted, AidCatalog.IsProtectedPath(path));

    [Fact]
    public void Problems_are_listed_for_the_administrator()
    {
        PreauSettings settings = new()
        {
            Modes = [new() { Id = "a", Name = "A", Aids = ["inconnue"] }, new() { Id = "a", Name = " " }],
            CustomAids = [new() { Id = "jeu", Name = "Jeu", Description = "", Kind = AidKind.Program, Paths = ["C:/jeu.exe"] }],
            ResumeMinutes = 500,
        };
        Assert.Equal(5, settings.Validate(_catalog).Count);
    }

    [Fact]
    public void A_custom_program_can_be_used_by_a_mode()
    {
        Aid custom = new() { Id = "scratch", Name = "Scratch", Description = "", Kind = AidKind.Program, Paths = ["%ProgramFiles%/Scratch 3/Scratch 3.exe"] };
        PreauSettings settings = new() { CustomAids = [custom], Modes = [new() { Id = "techno", Name = "Techno", Aids = ["scratch"] }] };
        Assert.Empty(settings.Validate(_catalog));
    }

    [Fact]
    public void A_catalog_refuses_duplicates_and_bad_ids()
    {
        Assert.Throws<InvalidDataException>(() => _catalog.With([_catalog.Find(AidIds.GeoGebra)!]));
        using MemoryStream json = new(Encoding.UTF8.GetBytes("""[{ "id": "../x", "name": "", "description": "", "kind": "Builtin" }]"""));
        Assert.Throws<InvalidDataException>(() => new AidCatalog(AidCatalog.Read(json)));
    }

    [Fact]
    public void Missing_fields_keep_their_default_value()
    {
        PreauSettings settings = System.Text.Json.JsonSerializer.Deserialize("{}", PreauJsonContext.Default.PreauSettings)!;

        Assert.Equal("Examen", settings.AccountName);
        Assert.Equal(3, settings.Modes.Count);
        Assert.True(settings.AutomaticUpdates);
        Assert.All(AidCatalog.LoadBuiltin().All, a => Assert.NotNull(a.Paths));
    }

    [Theory]
    [InlineData("%ProgramFiles%/Outils/*", true)]
    [InlineData("%ProgramFiles(x86)%/Éditeur/Logiciel/*", true)]
    [InlineData("%ProgramFiles%/*", false)]
    [InlineData("%ProgramFiles%//*", false)]
    [InlineData("%ProgramFiles%/../Windows/*", false)]
    [InlineData("%ProgramFiles%/WindowsApps/*", false)]
    [InlineData("%ProgramFiles%/Common Files/Outils/*", false)]
    [InlineData("%windir%/System32/*", false)]
    [InlineData("C:/Users/Public/*", false)]
    [InlineData("%ProgramFiles%/Outils/lecteur.exe", false)]
    public void Only_the_folder_of_one_program_can_be_allowed(string path, bool isAllowed) => Assert.Equal(isAllowed, AidCatalog.IsProtectedFolder(path));
}
