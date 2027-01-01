using Preau.App.Exam;
using Preau.Core.Copies;
using Preau.Core.Link;
using Preau.Core.Sessions;
using Preau.Core.Settings;

namespace Preau.App.Tests;

/// <summary>Un bureau inventé : pas de service, pas de LibreOffice, pas de clé.</summary>
internal sealed class FakeDesk : IExamDesk
{
    public static DateTimeOffset Morning { get; } = new(new DateTime(2027, 1, 5, 10, 42, 0, DateTimeKind.Local));

    public List<Request> Requests { get; } = [];

    public ExamStatus Status { get; set; } = new() { Phase = ExamPhase.Choosing, InternetCut = true };

    public Preau.Core.Checks.HealthReport? Report { get; set; }

    public bool SaveWorks { get; set; } = true;

    public bool OfficeAnswers { get; set; } = true;

    public bool CloseWorks { get; set; } = true;

    public static UsbKey Teacher { get; } = new(@"E:\", "PROF (E:)");

    public static UsbKey Other { get; } = new(@"F:\", "PHOTOS (F:)");

    public IReadOnlyList<UsbKey> Keys { get; set; } = [];

    public DeliveryProblem Problem { get; set; }

    public int? Battery { get; set; }

    public bool HasOffice { get; set; } = true;

    public IReadOnlyList<InstallState> Installing { get; set; } = [];

    public string? PreparedMode { get; private set; }

    public bool SheetOpened { get; private set; }

    public List<WorkFile> Files { get; } = [new("/bureau/Ma copie.odt", "Ma copie.odt", Morning, 1000)];

    public Task<Reply> SendAsync(Request request)
    {
        Requests.Add(request);
        bool ok = request.Kind switch
        {
            RequestKind.Save => SaveWorks,
            RequestKind.Close => CloseWorks,
            _ => true,
        };
        if (request.Kind == RequestKind.Start)
        {
            Status = Status with { Phase = ExamPhase.Working, StudentId = request.StudentId, ModeId = request.ModeId, Start = Morning, LastSave = Morning };
        }

        return Task.FromResult(new Reply { Ok = ok, Installed = true, Exam = Status, Report = Report, Installing = Installing, ExpectedStudentId = ExpectedStudentId });
    }

    public string? ExpectedStudentId { get; set; }

    /// <summary>Les préférences de chaque élève. Les autres n'ont rien choisi.</summary>
    public Dictionary<string, Preferences> Preferences { get; } = [];

    public Task PrepareSessionAsync() => Task.CompletedTask;

    public int FileTypeChecks { get; private set; }

    public Task KeepFileTypesAsync()
    {
        FileTypeChecks++;
        return Task.CompletedTask;
    }

    public Preferences LoadPreferences(string studentId) => Preferences.GetValueOrDefault(studentId) ?? new Preferences();

    public Task PrepareOfficeAsync(ExamMode mode)
    {
        PreparedMode = mode.Id;
        return Task.CompletedTask;
    }

    public Task OpenSheetAsync()
    {
        SheetOpened = true;
        return Task.CompletedTask;
    }

    public Task<SavedWork> SaveAllAsync(DateTimeOffset start) => Task.FromResult(new SavedWork(
        Files,
        [.. Files.Where(f => f.RelativePath.EndsWith(".odt", StringComparison.Ordinal))],
        OfficeAnswers));

    public string? Unsaved { get; set; }

    public Task<string?> FindUnsavedAsync() => Task.FromResult(Unsaved);

    public Task<bool> SaveChangedAsync() => Task.FromResult(OfficeAnswers);

    public Task<IReadOnlyList<UsbKey>> ListKeysAsync() => Task.FromResult(Keys);

    public UsbKey? Delivered { get; private set; }

    /// <summary>Le nom écrit sur la clé.</summary>
    public string? DeliveredName { get; private set; }

    public Task<DeliveryResult> DeliverAsync(UsbKey key, string studentName, DateTimeOffset start, SavedWork work)
    {
        (Delivered, DeliveredName) = (key, studentName);
        return Task.FromResult(new DeliveryResult(Problem, "Copie"));
    }

    /// <summary>L'élève a ouvert un dossier interdit.</summary>
    public bool HasStrayed { get; set; }

    public Task<bool> CloseForbiddenFoldersAsync()
    {
        bool closed = HasStrayed;
        HasStrayed = false;
        return Task.FromResult(closed);
    }

    public int? ReadBattery() => Battery;

    public sealed class Clock : TimeProvider
    {
        private DateTimeOffset _now = Morning;

        public override DateTimeOffset GetUtcNow() => _now.ToUniversalTime();

        public void Advance(double minutes) => Advance(TimeSpan.FromMinutes(minutes));

        public void Advance(TimeSpan time) => _now += time;
    }
}
