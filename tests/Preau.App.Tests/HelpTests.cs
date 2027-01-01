using System.Text.RegularExpressions;
using Avalonia.Headless.XUnit;
using Preau.App.Desk;
using Preau.Core.Settings;

namespace Preau.App.Tests;

public partial class HelpTests
{
    private static readonly string Folder = Path.Combine(AppContext.BaseDirectory, "Aide");

    private readonly FakePc _pc = new();

    [AvaloniaFact]
    public async Task The_help_opens_on_the_page_of_the_pupil_with_their_look()
    {
        _pc.Preferences[Student.FirstId] = new Preferences { Appearance = new Appearance { Font = FontChoice.OpenDyslexic, SpacedText = true, Theme = ThemeChoice.Dark } };
        StudentFlow student = new(_pc, FakePc.Account, new FakeDesk.Clock());
        MainFlow flow = new(_pc, student, management: null, isAdministrator: false, _ => { });

        flow.OpenHelpCommand.Execute(null);
        Assert.Equal("eleve.html?font=OpenDyslexic&theme=Dark&spaced", _pc.Opened);

        await student.OpenCopiesCommand.ExecuteAsync(null);
        flow.OpenHelpCommand.Execute(null);
        Assert.Equal("eleve.html?font=OpenDyslexic&theme=Dark&spaced#copies", _pc.Opened);
    }

    [AvaloniaFact]
    public async Task Every_page_of_the_pupil_and_of_management_is_in_their_help()
    {
        DeskFlow management = new(_pc, new SetupFlowTests.FakeKit(), _pc.Settings, new FakeDesk.Clock());
        MainFlow flow = new(_pc, new StudentFlow(_pc, FakePc.Account, new FakeDesk.Clock()), management, isAdministrator: true, _ => { });
        await CheckAsync(management.OpenStudentsCommand, "eleves");
        StudentsPage students = (StudentsPage)management.Page!;
        await CheckAsync(students.OpenLookCommand, "preferences", students.Students[0]);
        await CheckAsync(management.OpenModesCommand, "modes");
        await CheckAsync(management.OpenKitCommand, "trousse");
        await CheckAsync(management.OpenSoftwareCommand, "logiciels");
        await CheckAsync(management.OpenInternetCommand, "internet");
        await CheckAsync(management.OpenCopiesCommand, "copies");
        await CheckAsync(management.OpenSettingsCommand, "reglages");
        await CheckAsync(management.OpenVersionCommand, "pannes");

        await flow.ShowStudentCommand.ExecuteAsync(null);
        await CheckAsync(flow.Student.OpenLookCommand, "preferences");
        await CheckAsync(flow.Student.OpenCopiesCommand, "copies");

        async Task CheckAsync(CommunityToolkit.Mvvm.Input.IAsyncRelayCommand open, string page, object? parameter = null)
        {
            await open.ExecuteAsync(parameter);
            flow.OpenHelpCommand.Execute(null);
            string[] address = _pc.Opened!.Split('?', '#');
            Assert.Equal(page, address[^1]);
            Assert.Contains($"id=\"{page}\"", File.ReadAllText(Path.Combine(Folder, address[0])), StringComparison.Ordinal);
        }
    }

    /// <summary>Un lien ou une image qui manque ne se verrait que chez quelqu'un.</summary>
    [Theory]
    [InlineData("eleve.html")]
    [InlineData("gestion.html")]
    public void Every_link_and_image_of_the_help_exists(string manual)
    {
        string text = File.ReadAllText(Path.Combine(Folder, manual));
        string[] targets = [.. Target().Matches(text).Select(m => m.Groups[1].Value)];
        string[] images = [.. targets.Where(t => t.StartsWith("images/", StringComparison.Ordinal) && t != "images/ecrire.png")];
        Assert.NotEmpty(images);

        Assert.All(targets, t => Assert.True(t[0] == '#' ? text.Contains($"id=\"{t[1..]}\"", StringComparison.Ordinal) : File.Exists(Path.Combine(Folder, t)), t));
        Assert.All(images, i => Assert.True(File.Exists(Path.Combine(Folder, i.Replace(".png", "-sombre.png", StringComparison.Ordinal))), $"{i} en sombre"));
        Assert.All(Font().Matches(File.ReadAllText(Path.Combine(Folder, "aide.css"))), m => Assert.True(File.Exists(Path.Combine(Folder, m.Groups[1].Value)), m.Value));
    }

    [GeneratedRegex("(?:href|src)=\"([^\"]+)\"")]
    private static partial Regex Target();

    [GeneratedRegex(@"url\(([^)]+)\)")]
    private static partial Regex Font();
}
