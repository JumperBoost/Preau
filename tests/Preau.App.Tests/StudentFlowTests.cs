using Avalonia.Headless.XUnit;
using Preau.App.Desk;
using Preau.Core.Checks;
using Preau.Core.Copies;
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
        await flow.OpenCopiesCommand.ExecuteAsync(null);
        CopiesPage page = (CopiesPage)flow.Page!;
        Assert.Single(page.Months.SelectMany(m => m.Copies));
        Assert.Empty(page.Filters);
    }

    [AvaloniaFact]
    public async Task A_pupil_takes_a_copy_back_from_their_own_trash_but_cannot_erase_it()
    {
        StoredCopy other = FakePc.Copy(new DateTime(2027, 1, 5, 8, 5, 0, DateTimeKind.Local), "Contrôle", isOnKey: false, "eleve-2");
        _pc.Trash.Add(other with { Record = other.Record with { Deleted = FakeDesk.Morning } });
        StudentFlow flow = Create();
        await flow.RefreshAsync();
        Assert.Null(flow.TrashText);
        await flow.OpenCopiesCommand.ExecuteAsync(null);
        CopiesPage page = (CopiesPage)flow.Page!;
        page.AskDeleteCommand.Execute(null);
        await page.DeleteCommand.ExecuteAsync(null);
        Assert.Equal("Corbeille, 1 copie", page.TrashText);

        await flow.GoHomeCommand.ExecuteAsync(null);
        Assert.Equal("Corbeille, 1 copie", flow.TrashText);
        await flow.OpenTrashCommand.ExecuteAsync(null);
        Assert.Equal((true, false, "Retour à l'accueil"), (page.CanRestore, page.CanErase, page.BackText));
        await page.RestoreCommand.ExecuteAsync(null);

        Assert.Equal((4, "Mes copies"), (_pc.Copies.Count, page.Title));
        Assert.Equal("eleve-2", Assert.Single(_pc.Trash).StudentId);
    }

    [AvaloniaFact]
    public async Task An_account_without_a_pupil_says_so_and_can_still_start_an_exam()
    {
        StudentFlow flow = Create("S-1-5-21-9");
        await flow.RefreshAsync();
        Assert.Equal("Ce compte n'est pas relié à un élève", flow.Status.Title);
        Assert.DoesNotContain("Gestion", flow.Status.Detail, StringComparison.Ordinal);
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
        Assert.Equal(FontChoice.OpenDyslexic, flow.Look.Font);
        Assert.True(page.ShowsSeconds);
        Assert.Null(_pc.Saved);
    }

    [AvaloniaFact]
    public async Task An_administrator_who_is_also_a_pupil_has_two_tabs_each_with_its_own_look()
    {
        _pc.Settings = _pc.Settings with { Appearance = new Appearance { Theme = ThemeChoice.Light } };
        _pc.Preferences[Student.FirstId] = new Preferences { Appearance = new Appearance { Theme = ThemeChoice.Dark } };
        MainFlow flow = CreateManagement(FakePc.Account);
        Assert.True(flow.HasTabs);
        Assert.Same(flow.Management, flow.Current);

        await flow.ShowStudentCommand.ExecuteAsync(null);
        Assert.Equal(2, flow.Student.Copies.Count);
        await flow.ShowManagementCommand.ExecuteAsync(null);

        Assert.Equal([ThemeChoice.Light, ThemeChoice.Dark, ThemeChoice.Light], _looks.Select(l => l.Theme));
    }

    [AvaloniaFact]
    public async Task The_tab_of_the_pupil_comes_when_management_links_the_account()
    {
        const string account = "S-1-5-21-1";
        MainFlow flow = CreateManagement(account);
        Assert.False(flow.HasTabs);
        List<string?> changed = [];
        flow.PropertyChanged += (_, e) => changed.Add(e.PropertyName);

        await flow.Management!.OpenStudentsCommand.ExecuteAsync(null);
        ((StudentsPage)flow.Management.Page!).Students[0].Accounts.Single(a => a.Sid == account).Command.Execute(null);

        Assert.True(flow.HasTabs);
        Assert.Contains(nameof(MainFlow.HasTabs), changed);
    }

    [AvaloniaTheory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Management_opens_in_its_own_window_when_windows_agrees(bool isAllowed)
    {
        _pc.ManagementAllowed = isAllowed;
        MainFlow flow = new(_pc, Create(), management: null, isAdministrator: true, _looks.Add);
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

    private StudentFlow Create(string account = FakePc.Account) => new(_pc, account, new FakeDesk.Clock());

    private MainFlow CreateManagement(string account) => new(
        _pc,
        Create(account),
        new DeskFlow(_pc, new SetupFlowTests.FakeKit(), _pc.Settings, new FakeDesk.Clock()),
        isAdministrator: true,
        _looks.Add);
}
