using Avalonia.Headless.XUnit;
using Preau.App.Desk;
using Preau.Core.Copies;
using Preau.Core.Checks;
using Preau.Core.Link;
using Preau.Core.Settings;

namespace Preau.App.Tests;

public class StudentFlowTests
{
    private readonly FakePc _pc = new();
    private readonly List<Appearance> _looks = [];

    [AvaloniaFact]
    public async Task Each_pupil_only_sees_their_own_copies()
    {
        _pc.Settings = _pc.Settings with { Students = [.. _pc.Settings.Students, new Student { Id = "eleve-2", Name = "Alix", AccountSid = "S-1-5-21-3" }] };
        _pc.Copies.Add(FakePc.Copy(new DateTime(2027, 1, 5, 8, 5, 0, DateTimeKind.Local), "Contrôle", isOnKey: false, "eleve-2"));
        StudentFlow flow = Create("S-1-5-21-3");

        await flow.RefreshAsync();

        Assert.Equal("eleve-2", Assert.Single(flow.Copies).Copy.StudentId);
        Assert.Equal("Mes copies", flow.CopiesTitle);
        Assert.Empty(flow.Students);
        await flow.OpenCopiesCommand.ExecuteAsync(null);
        CopiesPage page = (CopiesPage)flow.Page!;
        Assert.Single(page.Months.SelectMany(m => m.Copies));
        Assert.Empty(page.Filters);
    }

    [AvaloniaFact]
    public async Task A_pupil_can_delete_a_copy_but_not_read_the_trash()
    {
        StudentFlow flow = Create();
        await flow.OpenCopiesCommand.ExecuteAsync(null);
        CopiesPage page = (CopiesPage)flow.Page!;

        page.AskDeleteCommand.Execute(null);
        await page.DeleteCommand.ExecuteAsync(null);

        Assert.Single(_pc.Trash);
        Assert.Null(page.TrashText);
    }

    [AvaloniaFact]
    public async Task An_account_without_a_pupil_says_so_and_can_still_start_an_exam()
    {
        StudentFlow flow = Create("S-1-5-21-9");
        await flow.RefreshAsync();
        Assert.Equal("Ce compte n'est pas relié à un élève", flow.Status.Title);
        Assert.False(flow.ShowsCopies);

        await LeaveAsync(flow);

        Assert.True(_pc.SignInShown);
    }

    [AvaloniaFact]
    public async Task A_missing_aid_is_named()
    {
        _pc.Reply = _pc.Reply with { Report = FakePc.Report(new CheckItem("lirecouleur", "LireCouleur", CheckState.Missing, "lirecouleur")) };
        StudentFlow flow = Create();
        await flow.RefreshAsync();

        Assert.Equal("Prêt, mais il manque une aide", flow.Status.Title);
        Assert.Equal("LireCouleur", flow.Status.Detail);
    }

    [AvaloniaFact]
    public async Task The_sign_in_screen_comes_with_the_name_of_the_pupil()
    {
        StudentFlow flow = Create();
        await flow.RefreshAsync();
        Assert.Equal("Prêt pour un contrôle", flow.Status.Title);

        await LeaveAsync(flow);

        Assert.Equal(Student.FirstId, _pc.Requests.Single(r => r.Kind == RequestKind.ShowAccount).StudentId);
        Assert.True(_pc.SignInShown);
        Assert.True(flow.IsHome);
    }

    [AvaloniaFact]
    public async Task Preferences_belong_to_the_pupil_and_never_change_the_settings()
    {
        StudentFlow flow = Create();
        await flow.OpenLookCommand.ExecuteAsync(null);
        LookPage page = (LookPage)flow.Page!;

        page.Look.SetFontCommand.Execute(FontChoice.OpenDyslexic);
        page.SetClockCommand.Execute(ClockDisplay.MinutesAndSeconds);

        Preferences kept = _pc.Preferences[Student.FirstId];
        Assert.Equal((FontChoice.OpenDyslexic, ClockDisplay.MinutesAndSeconds), (kept.Appearance!.Font, kept.Clock));
        Assert.Equal(FontChoice.OpenDyslexic, _looks[^1].Font);
        Assert.True(page.ShowsSeconds);
        Assert.Null(_pc.Saved);
    }

    [AvaloniaFact]
    public async Task An_administrator_goes_from_one_pupil_to_the_other_without_changing_their_own_look()
    {
        _pc.Settings = _pc.Settings with { Students = [.. _pc.Settings.Students, new Student { Id = "eleve-2", Name = "Alix" }] };
        _pc.Preferences["eleve-2"] = new Preferences { Appearance = new Appearance { Theme = ThemeChoice.Dark } };
        DeskFlow management = new(_pc, new SetupFlowTests.FakeKit(), _pc.Settings, new FakeDesk.Clock(), _looks.Add);
        MainFlow flow = new(_pc, new StudentFlow(_pc, null, new FakeDesk.Clock(), null) { ShowsManagement = false }, management, hasTabs: true);
        Assert.Same(management, flow.Current);

        await flow.ShowStudentCommand.ExecuteAsync(null);
        Assert.Equal(["Camille", "Alix"], flow.Student.Students.Select(s => s.Label));
        Assert.Equal(2, flow.Student.Copies.Count);
        await flow.Student.ChooseStudentCommand.ExecuteAsync(flow.Student.Students[1]);
        Assert.True(flow.Student.HasNoCopies);
        Assert.Empty(_looks);
    }

    [AvaloniaTheory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Management_opens_in_its_own_window_when_windows_agrees(bool isAllowed)
    {
        _pc.ManagementAllowed = isAllowed;
        MainFlow flow = new(_pc, Create(), management: null, hasTabs: true);
        bool isReplaced = false;
        flow.Replaced += (_, _) => isReplaced = true;

        await flow.ShowManagementCommand.ExecuteAsync(null);

        Assert.Equal((isAllowed, true), (isReplaced, flow.IsStudent));
    }

    private static async Task LeaveAsync(StudentFlow flow)
    {
        await flow.LeaveCommand.ExecuteAsync(null);
        await ((DeparturePage)flow.Page!).Departure.ContinueCommand.ExecuteAsync(null);
    }

    private StudentFlow Create(string account = FakePc.Account) => new(_pc, account, new FakeDesk.Clock(), _looks.Add);
}
