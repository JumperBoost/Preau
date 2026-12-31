using Preau.Core.Copies;
using Preau.Core.Sessions;
using Preau.Core.Settings;

namespace Preau.Core.Tests;

public sealed class ExamControllerTests : IDisposable
{
    private readonly TemporaryFolder _folder = new();
    private readonly Machine _machine;
    private readonly Clock _clock = new();
    private readonly List<string> _log = [];
    private readonly CopyLibrary _copies;
    private readonly CopyVault _vault;
    private PreauSettings _settings = new();
    private ExamController _controller;

    public ExamControllerTests()
    {
        _machine = new Machine(_folder);
        _copies = new CopyLibrary(new PreauPaths(_folder.Path, ""), _clock);
        _vault = _copies.Of(Student.FirstId);
        _controller = Restart();
    }

    public void Dispose() => _folder.Dispose();

    /// <summary>Un service qui démarre : il ne connaît que ce qui est sur le disque.</summary>
    private ExamController Restart() => _controller = new ExamController(
        _machine, _copies, new SessionStore(Path.Combine(_folder.Path, "seances")), () => _settings, _clock, _log.Add);

    /// <summary>Ce que le premier élève peut retrouver.</summary>
    private StudentOpening? Found => _controller.Status.Openings.FirstOrDefault(o => o.StudentId == Student.FirstId);

    private void Start(string mode, StartKind kind, string student = Student.FirstId) => _controller.Start(student, mode, kind);

    private void OpenSession(string key)
    {
        _machine.Session = new ExamSession(3, key, IsInFront: true);
        _controller.Tick();
    }

    private void CloseWindows()
    {
        _machine.Session = null;
        _controller.Tick();
    }

    private void Write(string text)
    {
        _folder.Write("bureau/Ma copie.odt", text);
        File.SetLastWriteTimeUtc(_machine.Sheet, _clock.GetUtcNow().UtcDateTime);
    }

    private string? Desktop => File.Exists(_machine.Sheet) ? File.ReadAllText(_machine.Sheet) : null;

    [Fact]
    public void A_whole_exam_is_kept_and_the_account_is_clean_for_the_next_one()
    {
        OpenSession("a");
        Assert.Equal(ExamPhase.Choosing, _controller.Status.Phase);
        Assert.True(_controller.Status.InternetCut);
        Assert.Equal(1, _machine.AppShown);

        Start("maths", StartKind.New);
        Assert.Equal("maths", _machine.Mode);
        Write("réponse");
        _controller.Tick();
        Assert.True(_controller.SaveNow());
        _controller.MarkDelivered();
        Assert.True(_controller.Close());
        Assert.True(_machine.LoggedOff);
        CloseWindows();

        StoredCopy copy = Assert.Single(_vault.List());
        Assert.True(copy.Record.DeliveredToKey);
        Assert.NotNull(copy.Record.End);
        Assert.Equal("Maths", copy.Record.ModeName);
        Assert.Null(Desktop);
        Assert.True(_machine.HasInternet);
        Assert.Equal(ExamPhase.Idle, _controller.Status.Phase);
    }

    [Fact]
    public void A_copy_just_returned_can_be_taken_back()
    {
        OpenSession("a");
        Start("controle", StartKind.New);
        Write("réponse");
        _controller.Close();
        CloseWindows();

        _clock.Advance(TimeSpan.FromMinutes(5));
        OpenSession("b");
        Assert.Equal(Opening.OfferPrevious, Found?.Opening);
        Start("controle", StartKind.Previous);

        Assert.Equal("réponse", Desktop);
        Assert.Single(_vault.List());
    }

    [Fact]
    public void After_a_power_cut_everything_is_still_there()
    {
        OpenSession("a");
        Start("controle", StartKind.New);
        Write("gardé");
        _controller.Tick();
        Write("écrit juste avant la coupure");

        Restart();
        _clock.Advance(TimeSpan.FromMinutes(3));
        OpenSession("b");

        Assert.Equal(Opening.ContinueAfterFailure, Found?.Opening);
        Assert.Equal("controle", Found?.ModeId);
        Start("controle", StartKind.AfterFailure);
        Assert.Equal("écrit juste avant la coupure", Desktop);
        Assert.Single(Directory.GetFiles(_machine.Desktop));
        Assert.Single(_vault.List());
    }

    [Theory]
    [InlineData("")]
    [InlineData("\0\0\0\0\0")]
    public void A_power_cut_that_damaged_the_file_brings_back_the_kept_copy(string left)
    {
        OpenSession("a");
        Start("controle", StartKind.New);
        Write("gardé");
        _controller.Tick();
        Write(left);

        Restart();
        OpenSession("b");
        Start("controle", StartKind.AfterFailure);

        Assert.Equal("gardé", Desktop);
    }

    [Fact]
    public void After_a_power_cut_the_time_is_the_one_of_the_sheet_on_the_desktop()
    {
        OpenSession("a");
        Start("controle", StartKind.New);
        _clock.Advance(TimeSpan.FromMinutes(1));
        Write("réponse");
        _controller.Tick();
        _clock.Advance(TimeSpan.FromSeconds(50));
        Write("réponse complète");
        DateTimeOffset written = _clock.GetUtcNow();

        Restart();
        OpenSession("b");
        Assert.Equal(Opening.ContinueAfterFailure, Found?.Opening);
        Assert.Equal(written, Found?.Save);
    }

    [Fact]
    public void The_time_of_the_last_save_is_the_one_of_the_file()
    {
        OpenSession("a");
        Start("controle", StartKind.New);
        _controller.Tick();
        Assert.Null(_controller.Status.LastSave);

        Write("réponse");
        DateTimeOffset written = _clock.GetUtcNow();
        _clock.Advance(TimeSpan.FromMinutes(4));
        _controller.Tick();
        Assert.Equal(written, _controller.Status.LastSave);

        Restart();
        OpenSession("b");
        Assert.Equal(written, Found?.Save);
    }

    [Fact]
    public void A_service_restart_goes_unnoticed()
    {
        OpenSession("a");
        Start("controle", StartKind.New);
        Write("en cours");

        Restart();
        _controller.Tick();

        Assert.Equal(ExamPhase.Working, _controller.Status.Phase);
        Assert.Equal("en cours", Desktop);
        Assert.True(_controller.SaveNow());
    }

    [Fact]
    public void Signing_out_without_finishing_still_keeps_the_copy()
    {
        OpenSession("a");
        Start("controle", StartKind.New);
        Write("réponse");
        CloseWindows();

        StoredCopy copy = Assert.Single(_vault.List());
        Assert.Equal("réponse", File.ReadAllText(Path.Combine(_vault.FilesPath(copy.Folder), "Ma copie.odt")));
        Assert.Null(Desktop);
        OpenSession("b");
        Assert.Equal(Opening.OfferPrevious, Found?.Opening);
    }

    [Fact]
    public void Someone_else_in_front_of_the_screen_gets_internet_back()
    {
        OpenSession("a");
        _machine.Session = _machine.Session! with { IsInFront = false };
        _controller.Tick();
        Assert.True(_machine.HasInternet);

        _machine.Session = _machine.Session with { IsInFront = true };
        _controller.Tick();
        Assert.False(_machine.HasInternet);
    }

    [Fact]
    public void During_an_exam_only_an_administrator_gets_internet_back()
    {
        OpenSession("a");
        Start("controle", StartKind.New);
        _machine.Session = _machine.Session! with { IsInFront = false };
        _controller.Tick();
        Assert.False(_machine.HasInternet);

        _machine.Session = _machine.Session with { IsAdministratorInFront = true };
        _controller.Tick();
        Assert.True(_machine.HasInternet);
    }

    [Fact]
    public void A_copy_changed_after_the_key_is_no_longer_on_the_key()
    {
        OpenSession("a");
        Start("controle", StartKind.New);
        Write("première version");
        Assert.True(_controller.SaveNow());
        _controller.MarkDelivered();
        Assert.True(_controller.SaveNow());
        Assert.True(Assert.Single(_vault.List()).Record.DeliveredToKey);

        _clock.Advance(TimeSpan.FromMinutes(1));
        Write("suite");
        Assert.True(_controller.SaveNow());
        Assert.False(Assert.Single(_vault.List()).Record.DeliveredToKey);
    }

    [Fact]
    public void Closing_is_refused_while_the_copy_cannot_be_kept()
    {
        OpenSession("a");
        Start("controle", StartKind.New);
        Write("réponse");
        Directory.Delete(_folder.Sub("Copies"), recursive: true);
        File.WriteAllText(Path.Combine(_folder.Path, "Copies"), "un fichier à la place du dossier");

        Assert.False(_controller.Close());
        Assert.False(_machine.LoggedOff);
        Assert.True(_controller.Status.SaveFailing);
        Assert.Equal("réponse", Desktop);
    }

    [Fact]
    public void Files_left_by_someone_are_rescued_before_cleaning()
    {
        Write("oublié");
        OpenSession("a");

        StoredCopy copy = Assert.Single(_vault.List());
        Assert.Equal("Fichiers retrouvés", copy.Record.ModeName);
        Assert.Null(Desktop);
    }

    [Fact]
    public void A_filter_problem_never_stops_the_exam()
    {
        _machine.FilterFails = true;
        OpenSession("a");
        Start("controle", StartKind.New);

        Assert.Equal(ExamPhase.Working, _controller.Status.Phase);
        Assert.Contains(_log, l => l.StartsWith("Réglage du filtre", StringComparison.Ordinal));
    }

    [Fact]
    public void A_program_that_reopens_by_itself_is_announced_once()
    {
        OpenSession("a");
        Start("controle", StartKind.New);
        _clock.Advance(TimeSpan.FromMinutes(1));
        _machine.Forbidden = ["jeu"];
        _controller.Tick();
        ClosedProgram first = _controller.Status.Closed!;
        Assert.Equal("jeu", first.Name);

        _clock.Advance(TimeSpan.FromSeconds(2));
        _controller.Tick();
        Assert.Equal(first, _controller.Status.Closed);
        Assert.Single(_log, l => l.Contains("jeu", StringComparison.Ordinal));
    }

    /// <summary>L'élève peut ranger un cours sur le disque depuis son compte, avant ou pendant le contrôle.</summary>
    [Fact]
    public void What_the_pupil_prepared_is_closed_at_each_arrival()
    {
        OpenSession("a");
        Start("controle", StartKind.New);
        _controller.Tick();
        Assert.Equal(1, _machine.Closings);

        _machine.Session = _machine.Session! with { IsInFront = false };
        _controller.Tick();
        Assert.Equal(1, _machine.Closings);

        _machine.Session = _machine.Session with { IsInFront = true };
        _controller.Tick();
        Assert.Equal(2, _machine.Closings);
    }

    /// <summary>L'antivirus de Windows ouvre un programme à chaque retour : l'élève voyait « Ce logiciel reste fermé ».</summary>
    [Fact]
    public void A_program_opened_by_Windows_on_the_way_back_is_closed_quietly()
    {
        OpenSession("a");
        Start("controle", StartKind.New);
        _clock.Advance(TimeSpan.FromMinutes(5));
        _machine.Session = _machine.Session! with { IsInFront = false };
        _controller.Tick();

        _machine.Session = _machine.Session with { IsInFront = true };
        _machine.Forbidden = ["antivirus"];
        _controller.Tick();

        Assert.Contains(_log, l => l.Contains("antivirus", StringComparison.Ordinal));
        Assert.Null(_controller.Status.Closed);
    }

    [Fact]
    public void An_exam_where_nothing_was_written_leaves_no_copy()
    {
        OpenSession("a");
        Start("controle", StartKind.New);
        Assert.True(_controller.Close());
        CloseWindows();
        Assert.Empty(_vault.List());

        OpenSession("b");
        Assert.Null(Found);
    }

    [Fact]
    public void An_exam_with_only_the_subject_leaves_no_copy()
    {
        OpenSession("a");
        Start("maths", StartKind.New);
        Write("réponse");
        _controller.Close();
        CloseWindows();
        _clock.Advance(TimeSpan.FromMinutes(5));

        OpenSession("b");
        Start("controle", StartKind.New);
        string subject = Path.Combine(_machine.Desktop, "Sujet.pdf");
        File.WriteAllText(subject, "sujet");
        File.SetLastWriteTimeUtc(subject, _clock.GetUtcNow().UtcDateTime.AddDays(-1));
        _controller.Tick();
        Assert.True(_controller.Close());
        CloseWindows();

        Assert.Equal("Maths", Assert.Single(_vault.List()).Record.ModeName);
        Assert.False(File.Exists(subject));
        Assert.Single(Directory.EnumerateFiles(_folder.Path, "Sujet.pdf", SearchOption.AllDirectories)); // Dans la corbeille de Gestion.
        Assert.True(Assert.Single(_copies.ListDeleted()).Record.IsUnanswered);

        OpenSession("c");
        Assert.Equal("maths", Found?.ModeId);
    }

    [Fact]
    public void A_sheet_left_empty_does_not_hide_the_copy_before_it()
    {
        OpenSession("a");
        Start("maths", StartKind.New);
        Write("réponse");
        _controller.Close();
        CloseWindows();
        _clock.Advance(TimeSpan.FromMinutes(5));
        OpenSession("b");
        Start("controle", StartKind.New);
        _controller.Close();
        CloseWindows();

        _clock.Advance(TimeSpan.FromMinutes(5));
        OpenSession("c");
        Assert.Equal((Opening.OfferPrevious, "maths"), (Found?.Opening, Found?.ModeId));
        Start("maths", StartKind.Previous);
        Assert.Equal("réponse", Desktop);
        _controller.Close();
        CloseWindows();

        _clock.Advance(TimeSpan.FromMinutes(31)); // Le délai compte depuis la vraie copie.
        OpenSession("d");
        Assert.Null(Found);
    }

    [Fact]
    public void Each_student_finds_only_their_own_copy()
    {
        _settings = TwoStudents;
        OpenSession("a");
        Start("controle", StartKind.New);
        Write("de Zoé");
        _controller.Close();
        CloseWindows();

        _clock.Advance(TimeSpan.FromMinutes(5));
        OpenSession("b");
        Assert.Equal([Student.FirstId], _controller.Status.Openings.Select(o => o.StudentId));
        Assert.Throws<InvalidOperationException>(() => Start("maths", StartKind.New, "eleve-3"));
        Start("maths", StartKind.Previous, "eleve-2"); // Une demande fausse ne donne pas la copie d'un autre.
        Assert.Null(Desktop);
        Assert.Equal("eleve-2", _controller.Status.StudentId);
        Write("de Tom");
        _controller.Close();
        CloseWindows();

        // Le passage de Tom n'a pas fait perdre sa copie à Zoé.
        OpenSession("c");
        Assert.Equal([Student.FirstId, "eleve-2"], _controller.Status.Openings.Select(o => o.StudentId));
        Start("controle", StartKind.Previous);
        Assert.Equal("de Zoé", Desktop);
        Assert.Equal("de Tom", ReadCopy("eleve-2"));
    }

    [Fact]
    public void After_a_power_cut_another_student_starts_clean_and_nothing_is_lost()
    {
        _settings = TwoStudents;
        OpenSession("a");
        Start("controle", StartKind.New);
        Write("gardé");
        _controller.Tick();
        _clock.Advance(TimeSpan.FromMinutes(10));
        Write("écrit juste avant la coupure");
        DateTimeOffset written = _clock.GetUtcNow();

        Restart();
        OpenSession("b");
        Start("controle", StartKind.New, "eleve-2");
        Assert.Null(Desktop);
        Write("de Tom");
        _controller.Close();
        CloseWindows();

        OpenSession("c");
        Assert.Equal((Opening.ContinueAfterFailure, written), (Found?.Opening, Found?.Save));
        Start("controle", StartKind.AfterFailure);
        Assert.Equal("écrit juste avant la coupure", Desktop);
        Assert.Equal("de Tom", ReadCopy("eleve-2"));
    }

    [Fact]
    public void The_work_of_another_student_never_stays_in_a_new_exam()
    {
        _settings = TwoStudents;
        OpenSession("a");
        Start("controle", StartKind.New);
        Write("de Zoé");
        _controller.Close();
        using (File.Open(_machine.Sheet, FileMode.Open, FileAccess.Read, FileShare.None))
        {
            CloseWindows();
            OpenSession("b");
            Assert.Throws<InvalidOperationException>(() => Start("controle", StartKind.New, "eleve-2"));
            Assert.Equal(ExamPhase.Choosing, _controller.Status.Phase);
        }

        Start("controle", StartKind.New, "eleve-2"); // « Réessayer »
        Assert.Null(Desktop);
        Assert.Equal(ExamPhase.Working, _controller.Status.Phase);
        Assert.Empty(Directory.EnumerateFiles(Path.Combine(_folder.Path, "Copies", "eleve-2"), "*.odt", SearchOption.AllDirectories));
    }

    [Fact]
    public void The_clock_keeps_counting_after_a_power_cut_and_can_go_back_to_zero()
    {
        OpenSession("a");
        Start("controle", StartKind.New);
        DateTimeOffset start = _controller.Status.ClockStart!.Value;
        _clock.Advance(TimeSpan.FromMinutes(20));
        Restart();
        OpenSession("b");
        Start("controle", StartKind.AfterFailure);
        Assert.Equal(start, _controller.Status.ClockStart);

        _controller.SetClock(_clock.GetUtcNow());
        Assert.Equal(_clock.GetUtcNow(), _controller.Status.ClockStart);
        _controller.SetClock(start); // « Annuler »
        Assert.Equal(start, _controller.Status.ClockStart);
        _controller.SetClock(_clock.GetUtcNow().AddDays(1));
        Assert.Equal(_clock.GetUtcNow(), _controller.Status.ClockStart);
    }

    [Fact]
    public void A_deleted_copy_is_not_offered_again()
    {
        OpenSession("a");
        Start("controle", StartKind.New);
        Write("réponse");
        _controller.Close();
        CloseWindows();
        _copies.Delete(Student.FirstId, Assert.Single(_vault.List()).Folder);

        OpenSession("b");
        Assert.Null(Found);
    }

    private static PreauSettings TwoStudents { get; } =
        new() { Students = [new() { Id = Student.FirstId, Name = "Zoé" }, new() { Id = "eleve-2", Name = "Tom" }] };

    private string ReadCopy(string student)
    {
        CopyVault vault = _copies.Of(student);
        return File.ReadAllText(Path.Combine(vault.FilesPath(Assert.Single(vault.List()).Folder), "Ma copie.odt"));
    }

    private sealed class Clock : TimeProvider
    {
        private DateTimeOffset _now = new(2026, 1, 5, 9, 0, 0, TimeSpan.Zero);

        public override TimeZoneInfo LocalTimeZone => TimeZoneInfo.Utc;

        public override DateTimeOffset GetUtcNow() => _now;

        public void Advance(TimeSpan time) => _now += time;
    }

    private sealed class Machine(TemporaryFolder folder) : IExamMachine
    {
        private readonly string _blank = folder.Write("vierge.odt", "vierge");

        public string Desktop { get; } = folder.Sub("bureau");

        public string Sheet => Path.Combine(Desktop, "Ma copie.odt");

        public ExamSession? Session { get; set; }

        public bool HasInternet { get; private set; } = true;

        public bool LoggedOff { get; private set; }

        public bool FilterFails { get; set; }

        public int AppShown { get; private set; }

        public string? Mode { get; private set; }

        public ExamSession? FindSession() => Session;

        public bool Isolate()
        {
            HasInternet = false;
            return true;
        }

        public void Release() => HasInternet = true;

        public void ShowApp(ExamSession session) => AppShown++;

        public void ApplyMode(ExamMode mode)
        {
            if (FilterFails)
            {
                throw new InvalidOperationException("Windows a refusé.");
            }

            Mode = mode.Id;
        }

        public IReadOnlyList<string> Forbidden { get; set; } = [];

        public IReadOnlyList<string> CloseForbidden(ExamSession session) => Forbidden;

        public int Closings { get; private set; }

        public void ClosePrepared() => Closings++;

        public void ResetDesktopSettings()
        {
        }

        public WorkFolder OpenWorkFolder() => new(Desktop, _blank);

        public void LogOff(ExamSession session) => LoggedOff = true;
    }
}
