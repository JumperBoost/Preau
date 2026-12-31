using Avalonia.Headless.XUnit;
using Preau.App.Desk;
using Preau.App.Sheets;
using Preau.Core.Checks;
using Preau.Core.Copies;
using Preau.Core.Link;
using Preau.Core.Settings;
using Preau.Core.Updates;

namespace Preau.App.Tests;

public class DeskFlowTests
{
    private readonly FakePc _pc = new();
    private readonly List<Appearance> _looks = [];

    [AvaloniaFact]
    public async Task Home_says_the_pc_is_ready_and_shows_the_last_copies()
    {
        DeskFlow flow = Create();

        await flow.RefreshAsync();

        Assert.Equal("Prêt pour le prochain contrôle", flow.Status.Title);
        Assert.Equal("Vérifié aujourd'hui à 8 h 42.", flow.CheckedText);
        Assert.Equal("4 copies", flow.CopiesTitle);
        Assert.Equal(3, flow.Copies.Count);
        Assert.True(flow.HasMoreCopies);
        Assert.Equal(["Contrôle", "Sans correcteur", "Maths"], flow.Modes.Select(m => m.Name));
    }

    [AvaloniaFact]
    public async Task Home_names_what_is_wrong()
    {
        _pc.Reply = _pc.Reply with { Report = FakePc.Report(new CheckItem("loupe", "Loupe", CheckState.Blocked)) };
        DeskFlow flow = Create();

        await flow.RefreshAsync();

        Assert.False(flow.Status.IsReady);
        Assert.Equal("Loupe", flow.Status.Detail);
        Assert.Equal("attention", flow.Lines[0].Sign);
    }

    [AvaloniaFact]
    public async Task A_missing_aid_does_not_prevent_an_exam()
    {
        _pc.Reply = _pc.Reply with { Report = FakePc.Report(new CheckItem("cf", "Cartable Fantastique", CheckState.Missing, "cartable-fantastique")) };
        DeskFlow flow = Create();

        await flow.RefreshAsync();

        Assert.True(flow.Status.IsReady);
        Assert.False(flow.Modes[2].IsReady);
        Assert.True(flow.Modes[1].IsReady);
    }

    [AvaloniaFact]
    public async Task A_warning_on_a_mode_says_what_is_missing_and_where_to_fix_it()
    {
        _pc.Reply = _pc.Reply with
        {
            Report = FakePc.Report(
                new CheckItem("libreoffice", "LibreOffice", CheckState.Missing),
                new CheckItem("cf", "Cartable Fantastique", CheckState.Missing, "cartable-fantastique"),
                new CheckItem("loupe", "Loupe", CheckState.Blocked, "loupe")),
        };
        DeskFlow flow = Create();
        await flow.RefreshAsync();
        Assert.Equal(("LibreOffice n'est pas installé", "Installer"), (flow.Status.Title, flow.Status.RemedyLabel));
        Assert.Contains("Cartable Fantastique", flow.Modes[2].Problem, StringComparison.Ordinal);

        await flow.OpenModesCommand.ExecuteAsync(null);
        ModesPage page = (ModesPage)flow.Page!;
        Assert.Equal(
            ["LibreOffice n'est pas installé", "Cartable Fantastique n'est pas installé", "Loupe ne s'ouvre pas"],
            page.Problems.Select(p => p.Title));
        Assert.Equal([true, true, false], page.Problems.Select(p => p.IsMissing));
        Assert.Contains("en mode Maths", page.Problems[1].Text, StringComparison.Ordinal);

        await flow.GoHomeCommand.ExecuteAsync(null);
        await flow.FixCommand.ExecuteAsync(null);
        Assert.IsType<KitPage>(flow.Page);
    }

    [AvaloniaFact]
    public async Task The_time_to_resume_a_copy_goes_from_never_to_four_hours()
    {
        DeskFlow flow = Create();
        await flow.OpenSettingsCommand.ExecuteAsync(null);
        SettingsPage page = (SettingsPage)flow.Page!;
        Assert.Equal("30 minutes", page.ResumeText);

        while (page.ShortenResumeCommand.CanExecute(null))
        {
            page.ShortenResumeCommand.Execute(null);
        }

        Assert.Equal((0, "Jamais"), (_pc.Saved!.ResumeMinutes, page.ResumeText));
        while (page.ExtendResumeCommand.CanExecute(null))
        {
            page.ExtendResumeCommand.Execute(null);
        }

        Assert.Equal((240, "4 heures"), (_pc.Saved.ResumeMinutes, page.ResumeText));
    }

    [AvaloniaTheory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task The_report_goes_where_the_administrator_wants(bool isWanted)
    {
        _pc.ReportWanted = isWanted;
        DeskFlow flow = Create();
        await flow.OpenVersionCommand.ExecuteAsync(null);
        SheetRow report = Row((VersionPage)flow.Page!, "Rapport de panne");

        await SetupFlowTests.Press(report.Buttons.Single());

        Assert.Equal(isWanted ? "coche" : null, report.Picture);
    }

    [AvaloniaFact]
    public async Task A_silent_service_is_said_plainly()
    {
        _pc.Reply = Reply.Failure("");
        DeskFlow flow = Create();

        await flow.RefreshAsync();

        Assert.Equal("Préau ne répond pas", flow.Status.Title);
    }

    [AvaloniaFact]
    public async Task Checking_an_aid_in_a_mode_saves_it()
    {
        DeskFlow flow = Create();
        await flow.OpenModesCommand.ExecuteAsync(null);
        ModesPage page = Assert.IsType<ModesPage>(flow.Page);

        page.Lines.Single(l => l.Name == "Grammalecte").Cells[1].IsAllowed = true;

        Assert.Contains("grammalecte", _pc.Saved!.Modes[1].Aids);
        Assert.NotNull(page.Warning);
    }

    [AvaloniaFact]
    public async Task A_mode_can_be_added_renamed_and_removed()
    {
        DeskFlow flow = Create();
        await flow.OpenModesCommand.ExecuteAsync(null);
        ModesPage page = (ModesPage)flow.Page!;

        page.AddCommand.Execute(null);
        Assert.False(page.Editor!.CanSave);
        page.Editor.Name = " Dictée ";
        page.SaveCommand.Execute(null);
        Assert.Equal("Dictée", _pc.Saved!.Modes[3].Name);
        Assert.Empty(_pc.Saved.Modes[3].Aids);
        Assert.False(page.CanAdd);

        page.EditCommand.Execute(page.Columns[3]);
        page.DeleteCommand.Execute(null);
        Assert.Equal(3, _pc.Saved.Modes.Count);
    }

    [AvaloniaFact]
    public async Task A_copy_goes_to_the_key_later()
    {
        DeskFlow flow = Create();
        await flow.RefreshAsync();
        await flow.OpenCopyCommand.ExecuteAsync(flow.Copies[0]);
        CopiesPage page = (CopiesPage)flow.Page!;

        await page.DeliverCommand.ExecuteAsync(null);
        Assert.Equal("Brancher une clé, puis recommencer.", page.Note);

        _pc.Keys = [FakeDesk.Teacher];
        await page.DeliverCommand.ExecuteAsync(null);
        Assert.Equal("Copiée et relue. La clé peut être retirée.", page.Note);
        Assert.True(page.Selected!.IsOnKey);
    }

    [AvaloniaFact]
    public async Task With_several_keys_a_copy_waits_for_the_right_one()
    {
        _pc.Keys = [FakeDesk.Teacher, FakeDesk.Other];
        DeskFlow flow = Create();
        await flow.OpenCopiesCommand.ExecuteAsync(null);
        CopiesPage page = (CopiesPage)flow.Page!;

        await page.DeliverCommand.ExecuteAsync(null);
        Assert.Null(_pc.Delivered);
        Assert.Equal(_pc.Keys, page.Keys);

        await page.DeliverToCommand.ExecuteAsync(FakeDesk.Other);
        Assert.Equal(FakeDesk.Other, _pc.Delivered);
        Assert.Empty(page.Keys);
    }

    [AvaloniaFact]
    public async Task A_copy_that_fails_stays_to_be_done()
    {
        _pc.Keys = [FakeDesk.Teacher];
        _pc.Problem = DeliveryProblem.KeyFull;
        DeskFlow flow = Create();
        await flow.OpenCopiesCommand.ExecuteAsync(null);
        CopiesPage page = (CopiesPage)flow.Page!;

        await page.DeliverCommand.ExecuteAsync(null);

        Assert.Equal("La clé est pleine.", page.Note);
        Assert.False(page.Selected!.IsOnKey);
    }

    [AvaloniaFact]
    public async Task Installing_an_aid_prepares_libreoffice_without_waiting()
    {
        DeskFlow flow = Create();
        await flow.OpenKitCommand.ExecuteAsync(null);
        KitPage page = (KitPage)flow.Page!;

        await page.ActCommand.ExecuteAsync(page.Items.Single(i => i.Id == "lirecouleur"));

        Assert.Equal(RequestKind.CheckSoon, _pc.Requests[^1].Kind);
        Assert.Null(_pc.Saved);
    }

    [AvaloniaFact]
    public async Task A_missing_program_leads_to_its_official_page()
    {
        _pc.Missing.Add("%ProgramFiles%/Microsoft/Edge/Application/msedge.exe");
        DeskFlow flow = Create();
        await flow.OpenKitCommand.ExecuteAsync(null);
        KitPage page = (KitPage)flow.Page!;
        KitItem edge = page.Items.Single(i => i.Id == "pdf");
        Assert.True(edge.IsMissing);
        Assert.Equal("Voir le site", edge.ActionLabel);

        await page.ActCommand.ExecuteAsync(edge);

        Assert.Equal("https://www.microsoft.com/edge/download", _pc.Opened);
    }

    [AvaloniaFact]
    public async Task A_file_given_by_the_administrator_can_be_replaced_by_a_newer_one()
    {
        SetupFlowTests.FakeKit kit = new() { File = "Cartable 2.oxt" };
        DeskFlow flow = new(_pc, kit, new PreauSettings(), new FakeDesk.Clock(), _ => { });
        await flow.OpenKitCommand.ExecuteAsync(null);
        KitPage page = (KitPage)flow.Page!;
        KitItem Cartable() => page.Items.Single(i => i.Id == "cartable-fantastique");
        Assert.True(Cartable().IsMissing);
        Assert.False(Cartable().CanReplace);

        await page.ActCommand.ExecuteAsync(Cartable());
        Assert.False(Cartable().IsMissing);
        Assert.True(Cartable().CanReplace);

        await page.ActCommand.ExecuteAsync(Cartable());
        Assert.Equal(["cartable-fantastique", "cartable-fantastique"], kit.Installed);
        Assert.Equal([RequestKind.CheckSoon, RequestKind.CheckSoon], _pc.Requests.Select(r => r.Kind).Where(k => k == RequestKind.CheckSoon));
    }

    [AvaloniaFact]
    public async Task An_extension_can_be_added_then_removed()
    {
        _pc.File = Path.Combine(Path.GetTempPath(), "Dictionnaire.oxt");
        DeskFlow flow = Create();
        await flow.OpenKitCommand.ExecuteAsync(null);
        KitPage page = (KitPage)flow.Page!;

        await page.AddCommand.ExecuteAsync(null);
        await page.SaveCommand.ExecuteAsync(null);
        KitItem added = Assert.Single(page.Items, i => i.IsCustom);
        Assert.Equal("ajout-dictionnaire.oxt", _pc.CopiedExtension);
        Assert.Equal("Dictionnaire", added.Name);

        await page.RemoveCommand.ExecuteAsync(added);
        Assert.Empty(_pc.Saved!.CustomAids);
    }

    [AvaloniaFact]
    public async Task Settings_apply_at_once()
    {
        DeskFlow flow = Create();
        await flow.OpenSettingsCommand.ExecuteAsync(null);
        SettingsPage page = (SettingsPage)flow.Page!;

        page.Look.SetThemeCommand.Execute(ThemeChoice.Dark);
        page.HideAccountCommand.Execute(null);
        page.StudentName = " Nom ";

        Assert.Equal(ThemeChoice.Dark, _looks[^1].Theme);
        Assert.True(_pc.Saved!.HideAccount);
        Assert.Equal("Nom", _pc.Saved.StudentName);
        Assert.True(page.IsAccountHidden);
    }

    [AvaloniaFact]
    public async Task The_password_is_sent_to_the_service_and_forgotten()
    {
        DeskFlow flow = Create();
        await flow.OpenSettingsCommand.ExecuteAsync(null);
        SettingsPage page = (SettingsPage)flow.Page!;

        page.AskPasswordCommand.Execute(null);
        page.Password = "secret";
        await page.SavePasswordCommand.ExecuteAsync(null);

        Request request = Assert.Single(_pc.Requests, r => r.Kind == RequestKind.SetPassword);
        Assert.Equal("secret", request.Password);
        Assert.Equal("", page.Password);
        Assert.False(page.IsChangingPassword);
    }

    [AvaloniaFact]
    public async Task An_update_is_searched_then_installed()
    {
        _pc.Reply = _pc.Reply with { Update = new UpdateStatus { Checked = FakeDesk.Morning } };
        DeskFlow flow = Create();
        await flow.OpenVersionCommand.ExecuteAsync(null);
        VersionPage page = (VersionPage)flow.Page!;
        _pc.Reply = _pc.Reply with { Update = new UpdateStatus { Checked = FakeDesk.Morning, Ready = "0.2.0" } };

        await SetupFlowTests.Press(Row(page, "Mise à jour").Buttons.Single());
        Assert.Contains(_pc.Requests, r => r.Kind == RequestKind.Update);
        SheetButton install = Row(page, "Mise à jour").Buttons.Single();
        Assert.Equal("Installer maintenant", install.Label);
        Assert.False(_pc.UpdateStarted);

        await SetupFlowTests.Press(install);
        Assert.True(_pc.UpdateStarted);
    }

    [AvaloniaFact]
    public async Task The_student_is_told_about_a_missing_aid()
    {
        _pc.Reply = _pc.Reply with { Report = FakePc.Report(new CheckItem("lirecouleur", "LireCouleur", CheckState.Missing, "lirecouleur")) };
        StudentFlow flow = new(_pc, new PreauSettings(), new FakeDesk.Clock(), _looks.Add);
        await flow.RefreshAsync();

        Assert.Equal("Prêt, mais il manque une aide", flow.Status.Title);
        Assert.Equal("LireCouleur", flow.Status.Detail);
    }

    [AvaloniaFact]
    public async Task The_student_goes_to_the_sign_in_screen()
    {
        StudentFlow flow = new(_pc, new PreauSettings { HideAccount = true }, new FakeDesk.Clock(), _looks.Add);
        await flow.RefreshAsync();
        Assert.Equal("Prêt pour un contrôle", flow.Status.Title);

        flow.LeaveCommand.Execute(null);
        await flow.Departure.ContinueCommand.ExecuteAsync(null);

        Assert.Contains(_pc.Requests, r => r.Kind == RequestKind.ShowAccount);
        Assert.True(_pc.SignInShown);
    }

    [AvaloniaFact]
    public async Task An_administrator_can_start_an_exam_too()
    {
        DeskFlow flow = Create();
        await flow.OpenDepartureCommand.ExecuteAsync(null);
        DeparturePage page = Assert.IsType<DeparturePage>(flow.Page);

        await page.Departure.ContinueCommand.ExecuteAsync(null);

        Assert.True(_pc.SignInShown);
        Assert.True(flow.IsHome);
    }

    [AvaloniaFact]
    public async Task An_exam_account_that_cannot_open_is_explained()
    {
        _pc.Reply = Reply.Failure("Le compte n'a pas pu être refait.");
        DeskFlow flow = Create();
        await flow.OpenDepartureCommand.ExecuteAsync(null);
        DeparturePage page = (DeparturePage)flow.Page!;

        await page.Departure.ContinueCommand.ExecuteAsync(null);

        Assert.Equal("Le compte n'a pas pu être refait.", page.Departure.Problem);
        Assert.False(_pc.SignInShown);
    }

    [AvaloniaFact]
    public void The_student_changes_the_look_through_the_service()
    {
        StudentFlow flow = new(_pc, new PreauSettings(), new FakeDesk.Clock(), _looks.Add);

        flow.Look.SetFontCommand.Execute(FontChoice.OpenDyslexic);

        Assert.Equal(FontChoice.OpenDyslexic, Assert.Single(_pc.Requests).Appearance!.Font);
        Assert.Single(_looks);
        Assert.Null(_pc.Saved);
    }

    private static SheetRow Row(VersionPage page, string title) => page.Rows.Single(r => r.Title == title);

    private DeskFlow Create() => new(_pc, new SetupFlowTests.FakeKit(), new PreauSettings(), new FakeDesk.Clock(), _looks.Add);
}
