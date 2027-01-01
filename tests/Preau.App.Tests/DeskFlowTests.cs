using Avalonia.Headless.XUnit;
using CommunityToolkit.Mvvm.Input;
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
        Assert.Equal("attention", flow.Lines[1].Sign);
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
        DeskFlow flow = new(_pc, kit, new PreauSettings(), new FakeDesk.Clock());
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

        page.AddCommand.Execute(null);
        await page.AddFileCommand.ExecuteAsync(null);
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

        Assert.Equal(ThemeChoice.Dark, flow.Look.Theme);
        Assert.True(_pc.Saved!.HideAccount);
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
    public async Task An_exam_without_an_answer_is_not_waiting_for_a_key()
    {
        StoredCopy subject = _pc.Copies[0];
        _pc.Copies.Clear();
        _pc.Trash.Add(subject with { Record = subject.Record with { IsUnanswered = true, Deleted = FakeDesk.Morning } });
        DeskFlow flow = Create();
        await flow.OpenCopiesCommand.ExecuteAsync(null);
        CopiesPage page = (CopiesPage)flow.Page!;
        await page.ShowTrashCommand.ExecuteAsync(null);

        CopyCard card = Assert.Single(Assert.Single(page.Months).Copies).Card;
        Assert.Equal(("Sans réponse", false), (card.KeyText, card.IsWaitingForKey));
    }

    [AvaloniaFact]
    public async Task A_deleted_copy_waits_in_the_trash_and_can_come_back()
    {
        DeskFlow flow = Create();
        await flow.OpenCopiesCommand.ExecuteAsync(null);
        CopiesPage page = (CopiesPage)flow.Page!;
        Assert.Null(page.TrashText);

        page.AskDeleteCommand.Execute(null);
        Assert.True(page.IsDeleting);
        page.KeepCopyCommand.Execute(null);
        Assert.Equal(4, _pc.Copies.Count);
        page.AskDeleteCommand.Execute(null);
        await page.DeleteCommand.ExecuteAsync(null);
        Assert.Equal((3, "Corbeille, 1 copie"), (_pc.Copies.Count, page.TrashText));

        await page.ShowTrashCommand.ExecuteAsync(null);
        Assert.Equal(("Corbeille", "Retour aux copies"), (page.Title, page.BackText));
        await ((IAsyncRelayCommand)page.Back!).ExecuteAsync(null);
        Assert.Equal(("Copies", "Retour à l'accueil", false), (page.Title, page.BackText, page.IsTrash));
        await page.ShowTrashCommand.ExecuteAsync(null);
        Assert.False(page.CanAct);
        Assert.Equal("Supprimée le 5 janvier.\nGardée jusqu'au 4 février.", page.TrashDates);
        await page.RestoreCommand.ExecuteAsync(null);
        Assert.Equal((4, false, null), (_pc.Copies.Count, page.IsTrash, page.TrashText));
    }

    /// <summary>Sinon, la copie d'après serait montrée à la place, et supprimée par erreur.</summary>
    [AvaloniaFact]
    public async Task A_copy_chosen_while_another_one_leaves_stays_chosen()
    {
        DeskFlow flow = Create();
        await flow.OpenCopiesCommand.ExecuteAsync(null);
        CopiesPage page = (CopiesPage)flow.Page!;
        (string second, string third) = (_pc.Copies[2].Folder, _pc.Copies[3].Folder);

        _pc.WhileWorking = () => Choose(second);
        await page.DeleteCommand.ExecuteAsync(null);
        Assert.Equal((second, "La copie est dans la corbeille."), (page.Selected!.Copy.Folder, page.Note));

        _pc.WhileWorking = null;
        Task reading = page.FilterCommand.ExecuteAsync(new StudentFilter(null, "Tous", true));
        Choose(third);
        await reading;
        Assert.Equal(third, page.Selected!.Copy.Folder);

        void Choose(string folder) => page.SelectCommand.Execute(page.Months.SelectMany(m => m.Copies).Single(r => r.Card.Copy.Folder == folder));
    }

    [AvaloniaFact]
    public async Task Management_reads_the_trash_of_each_pupil_and_can_erase_a_copy_for_good()
    {
        AddSecondStudent();
        foreach (StoredCopy copy in (StoredCopy[])[_pc.Copies[0], _pc.Copies[^1]])
        {
            _pc.Copies.Remove(copy);
            _pc.Trash.Add(copy with { Record = copy.Record with { Deleted = FakeDesk.Morning } });
        }

        DeskFlow flow = Create();
        await flow.RefreshAsync();
        Assert.Equal("Corbeille, 2 copies", flow.TrashText);
        await flow.OpenTrashCommand.ExecuteAsync(null);
        CopiesPage page = (CopiesPage)flow.Page!;
        Assert.Equal((true, true, true), (page.IsTrash, page.CanRestore, page.CanErase));
        await page.FilterCommand.ExecuteAsync(page.Filters.Single(f => f.Label == "Alix"));
        Assert.Equal("eleve-2", page.Selected!.Copy.StudentId);

        page.AskDeleteCommand.Execute(null);
        Assert.Equal("Supprimer définitivement ?", page.DeleteTitle);
        page.KeepCopyCommand.Execute(null);
        Assert.Equal(2, _pc.Trash.Count);
        page.AskDeleteCommand.Execute(null);
        await page.DeleteCommand.ExecuteAsync(null);

        Assert.Equal(Student.FirstId, Assert.Single(_pc.Trash).StudentId);
        Assert.Equal((3, true), (_pc.Copies.Count, page.IsTrash));
        Assert.DoesNotContain(_pc.Requests, r => r.Kind == RequestKind.DeleteCopy);
    }

    [AvaloniaFact]
    public async Task The_preferences_of_a_pupil_are_reached_from_the_page_of_the_pupils()
    {
        AddSecondStudent();
        DeskFlow flow = Create();
        await flow.OpenStudentsCommand.ExecuteAsync(null);
        StudentsPage students = (StudentsPage)flow.Page!;

        await students.OpenLookCommand.ExecuteAsync(students.Students[1]);
        LookPage page = (LookPage)flow.Page!;
        Assert.Equal("Préférences : Alix", page.Title);
        page.Look.SetFontCommand.Execute(FontChoice.OpenDyslexic);

        Assert.Equal(FontChoice.OpenDyslexic, _pc.Preferences["eleve-2"].Appearance!.Font);
        Assert.Equal(FontChoice.Luciole, flow.Look.Font);
        Assert.Null(_pc.Saved);
        await ((IAsyncRelayCommand)page.Back!).ExecuteAsync(null);
        Assert.Same(students, flow.Page);
    }

    [AvaloniaFact]
    public async Task Copies_can_be_filtered_by_pupil_and_go_to_the_key_under_the_right_name()
    {
        AddSecondStudent();
        _pc.Keys = [FakeDesk.Teacher];
        DeskFlow flow = Create();
        await flow.OpenCopiesCommand.ExecuteAsync(null);
        CopiesPage page = (CopiesPage)flow.Page!;
        Assert.Equal(["Tous", "Camille", "Alix"], page.Filters.Select(f => f.Label));

        await page.FilterCommand.ExecuteAsync(page.Filters[2]);
        CopyCard only = Assert.Single(page.Months.SelectMany(m => m.Copies)).Card;
        Assert.Equal("eleve-2", only.Copy.StudentId);
        await page.DeliverCommand.ExecuteAsync(null);
        Assert.Equal("Alix", _pc.DeliveredName);
    }

    [AvaloniaFact]
    public async Task A_pupil_is_added_linked_then_removed_without_losing_copies()
    {
        DeskFlow flow = Create();
        await flow.RefreshAsync();
        Assert.Equal(("1", "Élève", "relié à son compte"), (flow.Lines[0].Number, flow.Lines[0].Name, flow.Lines[0].Value));
        await flow.OpenStudentsCommand.ExecuteAsync(null);
        StudentsPage page = (StudentsPage)flow.Page!;
        Assert.False(Assert.Single(page.Students).CanRemove);

        page.AddCommand.Execute(null);
        StudentRow added = page.Students[1];
        Assert.Equal("Élève 2", added.Label);
        added.Name = " Alix ";
        Assert.Equal(["Aucun", "Parent"], added.Accounts.Select(a => a.Name)); // Celui de Camille est déjà pris.
        added.Accounts[1].Command.Execute(null);
        Student saved = _pc.Saved!.Students[1];
        Assert.Equal(("eleve-2", "Alix", "S-1-5-21-1"), (saved.Id, saved.Name, saved.AccountSid));

        page.RemoveCommand.Execute(page.Students[0]);
        Assert.Equal("Alix", Assert.Single(page.Students).Name);
        Assert.Equal("4 copies", Assert.Single(page.Removed).CopiesText);
        page.PutBackCommand.Execute(page.Removed[0]);
        Assert.Equal(2, page.Students.Count);
    }

    [AvaloniaFact]
    public async Task A_software_folder_shows_its_programs_before_it_is_accepted()
    {
        _pc.Folder = "%ProgramFiles%/Outil"; // Sous Linux, ce dossier n'a pas d'autre nom.
        _pc.Programs.AddRange(["outil.exe", "outil-Aide.exe"]);
        DeskFlow flow = Create();
        await flow.OpenKitCommand.ExecuteAsync(null);
        KitPage page = (KitPage)flow.Page!;

        page.AddCommand.Execute(null);
        await page.AddFolderCommand.ExecuteAsync(null);
        Assert.Equal("2 programmes seront permis : outil.exe, outil-Aide.exe", page.Editor!.Programs);
        Assert.Null(_pc.Saved);
        await page.SaveCommand.ExecuteAsync(null);
        Assert.Equal(["%ProgramFiles%/Outil/*"], Assert.Single(_pc.Saved!.CustomAids).Paths);
    }

    [AvaloniaTheory]
    [InlineData(@"C:\Program Files")]
    [InlineData(@"C:\Windows\System32")]
    [InlineData(@"C:\Users\Camille\Jeux")]
    [InlineData(@"D:\Outils")]
    public async Task A_folder_that_would_open_too_much_is_refused(string folder)
    {
        _pc.Folder = folder;
        _pc.Programs.Add("jeu.exe");
        DeskFlow flow = Create();
        await flow.OpenKitCommand.ExecuteAsync(null);
        KitPage page = (KitPage)flow.Page!;

        await page.AddFolderCommand.ExecuteAsync(null);

        Assert.Null(page.Editor);
        Assert.Contains("Program Files", page.Note, StringComparison.Ordinal);
    }

    [AvaloniaFact]
    public async Task A_place_where_the_student_can_write_is_refused()
    {
        (_pc.Folder, _pc.File, _pc.Writable) = ("%ProgramFiles%/Outil", "%ProgramFiles%/Outil/outil.exe", "%ProgramFiles%/Outil/Journaux");
        _pc.Programs.Add("outil.exe");
        DeskFlow flow = Create();
        await flow.OpenKitCommand.ExecuteAsync(null);
        KitPage page = (KitPage)flow.Page!;

        await page.AddFolderCommand.ExecuteAsync(null);
        Assert.Null(page.Editor);
        Assert.Contains("« Journaux »", page.Note, StringComparison.Ordinal);
        Assert.Contains("seulement le programme utile", page.Note, StringComparison.Ordinal);

        _pc.Writable = _pc.Folder; // Aucun programme n'y est sûr : ne pas proposer d'en choisir un.
        await page.AddFolderCommand.ExecuteAsync(null);
        Assert.EndsWith("Choisir un autre logiciel.", page.Note, StringComparison.Ordinal);

        page.AddCommand.Execute(null);
        await page.AddFileCommand.ExecuteAsync(null);
        Assert.Null(page.Editor);
        Assert.EndsWith("Choisir un autre logiciel.", page.Note, StringComparison.Ordinal);

        _pc.File = "/ailleurs/outil.exe";
        await page.AddFileCommand.ExecuteAsync(null);
        Assert.Contains("dans Program Files", page.Note, StringComparison.Ordinal);
    }

    private void AddSecondStudent()
    {
        _pc.Settings = _pc.Settings with { Students = [.. _pc.Settings.Students, new Student { Id = "eleve-2", Name = "Alix" }] };
        _pc.Copies.Add(FakePc.Copy(new DateTime(2026, 12, 11, 8, 5, 0, DateTimeKind.Local), "Contrôle", isOnKey: false, "eleve-2"));
    }

    private static SheetRow Row(VersionPage page, string title) => page.Rows.Single(r => r.Title == title);

    private DeskFlow Create() => new(_pc, new SetupFlowTests.FakeKit(), _pc.Settings, new FakeDesk.Clock());
}
