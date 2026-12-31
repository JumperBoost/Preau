using Avalonia.Headless.XUnit;
using Preau.App.Exam;
using Preau.Core.Copies;
using Preau.Core.Link;
using Preau.Core.Sessions;
using Preau.Core.Settings;

namespace Preau.App.Tests;

public class ExamFlowTests
{
    private readonly FakeDesk _desk = new();
    private readonly FakeDesk.Clock _clock = new();
    private readonly List<Appearance> _looks = [];
    private readonly ExamFlow _flow;

    public ExamFlowTests() => _flow = new ExamFlow(_desk, new PreauSettings(), _clock, _looks.Add);

    private static StudentOpening AfterFailure(string studentId) => new(studentId, Opening.ContinueAfterFailure, "maths", FakeDesk.Morning);

    private ExamFlow CreateForTwo() => new(
        _desk,
        new PreauSettings { Students = [new Student { Id = "eleve-1", Name = "Camille" }, new Student { Id = "eleve-2", Name = "Alix" }] },
        _clock,
        _looks.Add);

    private async Task WriteAsync()
    {
        await _flow.StartAsync();
        await _flow.BeginCommand.ExecuteAsync(null);
    }

    [AvaloniaFact]
    public async Task From_the_choice_to_the_sheet()
    {
        await _flow.StartAsync();
        Assert.Equal(ExamPage.Choice, _flow.Page);
        Assert.Equal("Mardi 5 janvier, 10 h 42", _flow.Today);

        _flow.SelectCommand.Execute(_flow.Modes[2]);
        await _flow.BeginCommand.ExecuteAsync(null);

        Assert.Equal(ExamPage.Working, _flow.Page);
        Assert.Equal("maths", _desk.PreparedMode);
        Assert.True(_desk.SheetOpened);
        Assert.Equal("Enregistré à 10 h 42", _flow.Label.Text);
    }

    [AvaloniaFact]
    public async Task The_time_goes_on_while_choosing()
    {
        await _flow.StartAsync();
        _clock.Advance(1);
        await _flow.RefreshAsync();
        Assert.Equal("Mardi 5 janvier, 10 h 43", _flow.Today);
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Without_libreoffice_the_pupil_knows_before_choosing(bool isInstalling)
    {
        _desk.HasOffice = isInstalling; // Son programme est déjà là, mais son installation n'est pas finie.
        _desk.Installing = isInstalling ? [new InstallState(InstallState.Office, InstallStep.Installing)] : [];
        await _flow.StartAsync();
        Assert.Equal("LibreOffice n'est pas installé", _flow.Message?.Title);

        await _flow.Message!.SecondaryCommand!.ExecuteAsync(null);
        Assert.Null(_flow.Message);
        Assert.Equal("LibreOffice n'est pas installé", _flow.WarningTitle);
        await _flow.BeginCommand.ExecuteAsync(null);
        Assert.Equal(ExamPage.Working, _flow.Page);
        Assert.False(_desk.SheetOpened);
    }

    [AvaloniaFact]
    public async Task The_copy_goes_to_the_key_then_the_session_closes()
    {
        await WriteAsync();
        await _flow.FinishCommand.ExecuteAsync(null);
        Assert.Equal(ExamPage.Finish, _flow.Page);
        Assert.False(_flow.Finish.CanDeliver);

        _desk.Keys = [FakeDesk.Teacher];
        await _flow.RefreshAsync();
        Assert.Equal(FakeDesk.Teacher, _flow.Finish.OnlyKey);
        await _flow.DeliverCommand.ExecuteAsync(_flow.Finish.OnlyKey);
        Assert.True(_flow.Finish.IsDelivered);
        Assert.Contains(_desk.Requests, r => r.Kind == RequestKind.Delivered);

        await _flow.CloseSessionCommand.ExecuteAsync(null);
        Assert.Null(_flow.Message);
        Assert.Equal(RequestKind.Close, _desk.Requests[^1].Kind);
    }

    [AvaloniaFact]
    public async Task Closing_with_an_unused_key_asks_first()
    {
        _desk.Keys = [FakeDesk.Teacher];
        await WriteAsync();
        await _flow.FinishCommand.ExecuteAsync(null);
        await _flow.CloseSessionCommand.ExecuteAsync(null);

        Assert.Equal("Fermer sans copier sur la clé ?", _flow.Message?.Title);
        Assert.DoesNotContain(_desk.Requests, r => r.Kind == RequestKind.Close);
        await _flow.Message!.SecondaryCommand!.ExecuteAsync(null);
        Assert.Contains(_desk.Requests, r => r.Kind == RequestKind.Close);
    }

    [AvaloniaFact]
    public async Task With_several_keys_the_pupil_says_which_one()
    {
        _desk.Keys = [FakeDesk.Teacher, FakeDesk.Other];
        await WriteAsync();
        await _flow.FinishCommand.ExecuteAsync(null);

        Assert.Null(_flow.Finish.OnlyKey);
        Assert.Equal(_desk.Keys, _flow.Finish.Choices);
        await _flow.DeliverCommand.ExecuteAsync(FakeDesk.Other);
        Assert.Equal(FakeDesk.Other, _desk.Delivered);
        Assert.Empty(_flow.Finish.Choices);
    }

    [AvaloniaTheory]
    [InlineData("La copie et son PDF y sont", "Ma copie.odt")]
    [InlineData("La copie y est", "Réponses.txt")]
    [InlineData("Les 2 fichiers et 1 PDF y sont", "Ma copie.odt", "Réponses.txt")]
    [InlineData("Les 2 fichiers y sont", "Réponses.txt", "Brouillon.txt")]
    public async Task The_finish_screen_says_what_is_really_on_the_key(string expected, params string[] names)
    {
        _desk.Files.Clear();
        _desk.Files.AddRange(names.Select(n => new WorkFile("/bureau/" + n, n, FakeDesk.Morning, 10)));
        _desk.Keys = [FakeDesk.Teacher];
        await WriteAsync();
        await _flow.FinishCommand.ExecuteAsync(null);
        await _flow.DeliverCommand.ExecuteAsync(FakeDesk.Teacher);
        Assert.Equal(expected, _flow.Finish.KeyTitle);
    }

    [AvaloniaFact]
    public async Task Text_files_are_watched_even_before_the_choice()
    {
        // Dans un compte neuf, Windows choisit le nouveau Bloc-notes, bloqué, quelques secondes après l'ouverture.
        await _flow.StartAsync();
        int checks = _desk.FileTypeChecks;
        await _flow.RefreshAsync();
        Assert.Equal(ExamPage.Choice, _flow.Page);
        Assert.Equal(checks + 1, _desk.FileTypeChecks);
    }

    [AvaloniaFact]
    public async Task A_text_not_saved_in_the_notepad_is_pointed_out()
    {
        await WriteAsync();
        _desk.Unsaved = "Sans titre – Bloc-notes";
        await _flow.FinishCommand.ExecuteAsync(null);
        Assert.Equal("Un texte n'est pas enregistré", _flow.Message?.Title);
        Assert.Equal(ExamPage.Working, _flow.Page);

        await _flow.Message!.SecondaryCommand!.ExecuteAsync(null);
        Assert.Equal(ExamPage.Finish, _flow.Page);
    }

    [AvaloniaTheory]
    [InlineData(DeliveryProblem.KeyFull, "La clé est pleine")]
    [InlineData(DeliveryProblem.KeyRemoved, "La clé a été retirée trop tôt")]
    [InlineData(DeliveryProblem.CopyDiffers, "La copie n'est pas arrivée sur la clé")]
    public async Task A_key_problem_is_explained(DeliveryProblem problem, string title)
    {
        _desk.Keys = [FakeDesk.Teacher];
        _desk.Problem = problem;
        await WriteAsync();
        await _flow.FinishCommand.ExecuteAsync(null);
        await _flow.DeliverCommand.ExecuteAsync(FakeDesk.Teacher);

        Assert.Equal(title, _flow.Message?.Title);
        Assert.False(_flow.Finish.IsDelivered);
    }

    [AvaloniaFact]
    public async Task A_failed_save_never_reaches_the_finish_screen()
    {
        await WriteAsync();
        _desk.SaveWorks = false;
        await _flow.FinishCommand.ExecuteAsync(null);

        Assert.Equal("Appeler le professeur", _flow.Message?.Title);
        Assert.Equal(ExamPage.Working, _flow.Page);
    }

    [AvaloniaFact]
    public async Task An_empty_sheet_is_pointed_out()
    {
        _desk.Files.Clear();
        _desk.Keys = [FakeDesk.Teacher];
        await WriteAsync();
        await _flow.FinishCommand.ExecuteAsync(null);

        Assert.Equal("La feuille est vide", _flow.Message?.Title);

        await _flow.Message!.SecondaryCommand!.ExecuteAsync(null); // Finir quand même.
        Assert.Equal("Pas de copie", _flow.Finish.SavedTitle);
        Assert.Null(_flow.Finish.OnlyKey);
        Assert.Equal("Rien à copier sur une clé", _flow.Finish.KeyTitle);
    }

    [AvaloniaFact]
    public async Task After_a_power_cut_one_click_is_enough()
    {
        _desk.Status = _desk.Status with { Openings = [AfterFailure(Student.FirstId)] };
        await _flow.StartAsync();
        Assert.Equal("Le contrôle peut continuer", _flow.Message?.Title);
        await _flow.Message!.PrimaryCommand.ExecuteAsync(null);

        Request start = _desk.Requests.Single(r => r.Kind == RequestKind.Start);
        Assert.Equal(("maths", StartKind.AfterFailure), (start.ModeId, start.Start));
        Assert.Equal(ExamPage.Working, _flow.Page);
    }

    [AvaloniaFact]
    public async Task With_several_pupils_nothing_starts_before_the_right_name()
    {
        _desk.Preferences["eleve-2"] = new Preferences { Appearance = new Appearance { Font = FontChoice.OpenDyslexic }, Clock = ClockDisplay.Hidden };
        _desk.Keys = [FakeDesk.Teacher];
        ExamFlow flow = CreateForTwo();
        await flow.StartAsync();
        Assert.Equal(ExamPage.Who, flow.Page);
        Assert.False(flow.ContinueAsStudentCommand.CanExecute(null)); // Rien ne dit qui est là.

        flow.SelectStudentCommand.Execute(flow.Students[1]);
        flow.ContinueAsStudentCommand.Execute(null);
        Assert.Equal((ExamPage.Choice, "Alix, mardi 5 janvier, 10 h 42"), (flow.Page, flow.Today));
        Assert.Equal(FontChoice.OpenDyslexic, _looks[^1].Font);
        Assert.False(flow.Label.Clock.IsShown);

        await flow.BeginCommand.ExecuteAsync(null);
        Assert.Equal("eleve-2", _desk.Requests.Single(r => r.Kind == RequestKind.Start).StudentId);
        await flow.FinishCommand.ExecuteAsync(null);
        await flow.DeliverCommand.ExecuteAsync(FakeDesk.Teacher);
        Assert.Equal("Alix", _desk.DeliveredName);
    }

    [AvaloniaFact]
    public async Task The_pupil_who_asked_for_the_exam_is_proposed_first_and_can_say_no()
    {
        _desk.ExpectedStudentId = "eleve-1";
        ExamFlow flow = CreateForTwo();
        await flow.StartAsync();
        Assert.True(flow.Students[0].IsSelected);

        flow.ContinueAsStudentCommand.Execute(null);
        flow.ChangeStudentCommand.Execute(null);
        Assert.Equal(ExamPage.Who, flow.Page);
        flow.SelectStudentCommand.Execute(flow.Students[1]);
        flow.ContinueAsStudentCommand.Execute(null);
        Assert.StartsWith("Alix", flow.Today, StringComparison.Ordinal);
    }

    [AvaloniaFact]
    public async Task After_a_power_cut_only_the_right_pupil_continues_the_copy()
    {
        _desk.Status = _desk.Status with { Openings = [AfterFailure("eleve-2")] };
        _desk.ExpectedStudentId = "eleve-1";
        ExamFlow flow = CreateForTwo();
        await flow.StartAsync();
        Assert.True(flow.Students[1].IsSelected);
        Assert.Null(flow.Message);

        flow.SelectStudentCommand.Execute(flow.Students[0]);
        flow.ContinueAsStudentCommand.Execute(null);
        Assert.Null(flow.Message);

        flow.ChangeStudentCommand.Execute(null);
        flow.SelectStudentCommand.Execute(flow.Students[1]);
        flow.ContinueAsStudentCommand.Execute(null);
        Assert.Equal("Le contrôle peut continuer", flow.Message?.Title);
    }

    [AvaloniaTheory]
    [InlineData(ClockDisplay.Minutes, "0 min", "24 min", "1 h 05")]
    [InlineData(ClockDisplay.MinutesAndSeconds, "0:00", "24:05", "1:05:12")]
    public async Task The_clock_counts_from_the_start_and_a_reset_can_be_undone(ClockDisplay display, string first, string second, string third)
    {
        _desk.Preferences[Student.FirstId] = new Preferences { Clock = display };
        await WriteAsync();
        ClockState time = _flow.Label.Clock;
        Assert.Equal(first, time.Text);

        _clock.Advance(new TimeSpan(0, 24, 5));
        TimeSpan next = _flow.UpdateClock();
        Assert.Equal((second, display == ClockDisplay.Minutes ? 55 : 1), (time.Text, next.TotalSeconds));

        _clock.Advance(new TimeSpan(0, 41, 7));
        _flow.UpdateClock();
        Assert.Equal(third, time.Text);

        await _flow.ResetClockCommand.ExecuteAsync(null);
        Assert.Equal((first, true), (time.Text, _flow.Label.CanUndo));
        Assert.Equal(_clock.GetLocalNow(), _desk.Requests[^1].ClockStart);
        await _flow.UndoClockCommand.ExecuteAsync(null);
        Assert.Equal((third, false), (time.Text, _flow.Label.CanUndo));
        Assert.Equal(FakeDesk.Morning, _desk.Requests[^1].ClockStart);

        await _flow.ResetClockCommand.ExecuteAsync(null);
        _clock.Advance(TimeSpan.FromSeconds(10));
        _flow.UpdateClock();
        Assert.False(_flow.Label.CanUndo);
    }

    [AvaloniaFact]
    public async Task The_label_turns_yellow_when_something_must_be_done()
    {
        await WriteAsync();
        _desk.Battery = 14;
        await _flow.RefreshAsync();
        Assert.Equal((true, "Batterie à 14 % : brancher le PC"), (_flow.Label.IsWarning, _flow.Label.Text));

        _desk.Status = _desk.Status with { InternetCut = false };
        await _flow.RefreshAsync();
        Assert.Equal("Débrancher l'appareil qui donne Internet", _flow.Label.Text);

        _desk.Status = _desk.Status with { InternetCut = true, LastSave = FakeDesk.Morning };
        _desk.Battery = null;
        await _flow.RefreshAsync();
        Assert.False(_flow.Label.IsWarning);
    }

    [AvaloniaFact]
    public async Task The_label_only_shows_a_time_that_LibreOffice_or_the_disk_confirms()
    {
        await WriteAsync();
        _clock.Advance(1);
        await _flow.RefreshAsync();
        await _flow.RefreshAsync();
        Assert.Equal("Enregistré à 10 h 43", _flow.Label.Text);

        _desk.OfficeAnswers = false;
        for (int i = 0; i < 4; i++)
        {
            _clock.Advance(1);
            await _flow.RefreshAsync();
        }

        Assert.Equal((true, "Appuyer sur Ctrl et S pour enregistrer"), (_flow.Label.IsWarning, _flow.Label.Text));

        _desk.Status = _desk.Status with { LastSave = FakeDesk.Morning.AddMinutes(5) };
        await _flow.RefreshAsync();
        Assert.Equal((false, "Enregistré à 10 h 47"), (_flow.Label.IsWarning, _flow.Label.Text));
    }

    [AvaloniaFact]
    public async Task Finishing_waits_for_LibreOffice_but_never_holds_the_pupil()
    {
        await WriteAsync();
        _desk.OfficeAnswers = false;
        await _flow.FinishCommand.ExecuteAsync(null);
        Assert.Equal("LibreOffice n'a pas tout enregistré", _flow.Message?.Title);
        Assert.Equal(ExamPage.Working, _flow.Page);

        await _flow.Message!.PrimaryCommand.ExecuteAsync(null);
        Assert.Equal("Finir quand même", _flow.Message!.Primary);
        await _flow.Message.PrimaryCommand.ExecuteAsync(null);
        Assert.Equal(ExamPage.Finish, _flow.Page);
    }

    [AvaloniaFact]
    public async Task Preau_restarted_during_the_exam_goes_straight_to_the_label()
    {
        _desk.Status = _desk.Status with { Phase = ExamPhase.Working, ModeId = "maths", StudentId = "eleve-2", Start = FakeDesk.Morning.AddMinutes(-20), ClockStart = FakeDesk.Morning.AddMinutes(-3) };
        ExamFlow flow = CreateForTwo();
        await flow.StartAsync();

        Assert.Equal((ExamPage.Working, "3 min"), (flow.Page, flow.Label.Clock.Text));
        Assert.DoesNotContain(_desk.Requests, r => r.Kind == RequestKind.Start);
    }

    [AvaloniaFact]
    public async Task A_forbidden_folder_is_explained_and_the_sheet_comes_back()
    {
        _desk.HasStrayed = true;
        await _flow.WatchExplorerAsync();
        Assert.Null(_flow.Message); // Le contrôle n'a pas commencé.

        await WriteAsync();
        await _flow.WatchExplorerAsync();
        Assert.Equal("Ce dossier reste fermé", _flow.Message?.Title);
        await _flow.Message!.PrimaryCommand.ExecuteAsync(null);
        Assert.Null(_flow.Message);

        await _flow.WatchExplorerAsync();
        Assert.Null(_flow.Message);
    }
}
