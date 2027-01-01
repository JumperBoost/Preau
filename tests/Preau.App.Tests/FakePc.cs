using Preau.App.Desk;
using Preau.Core.Checks;
using Preau.Core.Copies;
using Preau.Core.Link;
using Preau.Core.Locking;
using Preau.Core.Sessions;
using Preau.Core.Settings;
using Preau.Windows.Accounts;

namespace Preau.App.Tests;

/// <summary>Un PC inventé pour Gestion et l'accès de l'élève.</summary>
internal sealed class FakePc : IDesk
{
    public List<Request> Requests { get; } = [];

    public List<string> Missing { get; } = [];

    /// <summary>Ce que le service garde : les réglages que Gestion écrit s'y retrouvent.</summary>
    public PreauSettings Settings { get; set; } = new() { Students = [new Student { Id = Student.FirstId, Name = "Camille", AccountSid = Account }] };

    public const string Account = "S-1-5-21-2";

    public Dictionary<string, Preferences> Preferences { get; } = [];

    public List<WindowsAccount> Accounts { get; } = [new("S-1-5-21-1", "Parent", IsAdministrator: true), new(Account, "Camille", IsAdministrator: false)];

    public List<StoredCopy> Copies { get; } =
    [
        Copy(new DateTime(2027, 1, 4, 14, 10, 0, DateTimeKind.Local), "Contrôle", isOnKey: false),
        Copy(new DateTime(2026, 12, 18, 9, 55, 0, DateTimeKind.Local), "Maths", isOnKey: true),
        Copy(new DateTime(2026, 12, 15, 11, 5, 0, DateTimeKind.Local), "Sans correcteur", isOnKey: true),
        Copy(new DateTime(2026, 12, 10, 10, 20, 0, DateTimeKind.Local), "Contrôle", isOnKey: true),
    ];

    public Reply Reply { get; set; } = new()
    {
        Ok = true,
        Installed = true,
        Exam = new ExamStatus { Phase = ExamPhase.Idle },
        Report = Report(),
    };

    public PreauSettings? Saved { get; private set; }

    public List<StoredCopy> Trash { get; } = [];

    public IReadOnlyList<UsbKey> Keys { get; set; } = [];

    public UsbKey? Delivered { get; private set; }

    public DeliveryProblem Problem { get; set; }

    /// <summary>Le nom écrit sur la clé.</summary>
    public string? DeliveredName { get; private set; }

    public string? File { get; set; }

    public string? Folder { get; set; }

    public List<string> Programs { get; } = [];

    public string? Writable { get; set; }

    public string? CopiedExtension { get; private set; }

    /// <summary>Faux : l'administrateur a fermé la fenêtre « Enregistrer sous ».</summary>
    public bool ReportWanted { get; set; } = true;

    public string? Opened { get; private set; }

    public bool SignInShown { get; private set; }

    public bool RemovalStarted { get; private set; }

    public string Version => "0.1.1";

    public SoftwareList Software { get; } = SoftwareList.LoadBuiltin();

    public static HealthReport Report(params CheckItem[] items) => new()
    {
        Time = FakeDesk.Morning.AddHours(-2),
        WindowsVersion = "26H2",
        PreauVersion = "0.1.1",
        SoftwareVersion = 1,
        Items = items,
    };

    /// <summary>Ce que la personne fait pendant que le service travaille.</summary>
    public Action? WhileWorking { get; set; }

    public Task<Reply> SendAsync(Request request, TimeSpan? timeout = null)
    {
        Requests.Add(request);
        WhileWorking?.Invoke();
        switch (request.Kind)
        {
            case RequestKind.DeleteCopy:
                Move(request, Copies, Trash, FakeDesk.Morning);
                break;
            case RequestKind.RestoreCopy:
                Move(request, Trash, Copies, null);
                break;
            case RequestKind.EraseCopy:
                Trash.Remove(Find(request, Trash));
                break;
            case RequestKind.SetPreferences:
                Preferences[request.StudentId!] = request.Preferences!;
                break;
        }

        return Task.FromResult(Reply);
    }

    private static void Move(Request request, List<StoredCopy> from, List<StoredCopy> to, DateTimeOffset? deleted)
    {
        StoredCopy copy = Find(request, from);
        from.Remove(copy);
        to.Insert(0, copy with { Record = copy.Record with { Deleted = deleted } });
    }

    private static StoredCopy Find(Request request, List<StoredCopy> copies) =>
        copies.Single(c => c.StudentId == request.StudentId && c.Folder == request.CopyFolder);

    public PreauSettings LoadSettings() => Settings;

    public Preferences LoadPreferences(string studentId) => Preferences.GetValueOrDefault(studentId) ?? new Preferences();

    public IReadOnlyList<WindowsAccount> ListAccounts(string examAccount) => Accounts;

    public bool IsInstalled(IReadOnlyList<string> paths) => !paths.Any(Missing.Contains);

    public IReadOnlyList<string> ListStudentFolders() => [.. Copies.Select(c => c.StudentId).Distinct()];

    public IReadOnlyList<StoredCopy> ListCopies(IEnumerable<string> studentIds) => [.. Copies.Where(c => studentIds.Contains(c.StudentId))];

    public IReadOnlyList<StoredCopy> ListDeletedCopies(IEnumerable<string> studentIds) => [.. Trash.Where(c => studentIds.Contains(c.StudentId))];

    public void OpenCopy(StoredCopy copy) => Opened = copy.Folder;

    public Task<IReadOnlyList<UsbKey>> ListKeysAsync() => Task.FromResult(Keys);

    public Task<DeliveryResult> DeliverAsync(UsbKey key, StoredCopy copy, string studentName)
    {
        (Delivered, DeliveredName) = (key, studentName);
        if (Problem == DeliveryProblem.None)
        {
            Copies[Copies.IndexOf(copy)] = copy with { Record = copy.Record with { DeliveredToKey = true } };
        }

        return Task.FromResult(new DeliveryResult(Problem, "Copie"));
    }

    public void SaveSettings(PreauSettings settings) => Settings = Saved = settings;

    public Task<string?> ChooseFileAsync() => Task.FromResult(File);

    public Task<string?> ChooseFolderAsync() => Task.FromResult(Folder);

    public IReadOnlyList<string> ListPrograms(string folder) => Programs;

    public string? FindWritable(string path) => Writable;

    public void CopyExtension(string file, string name) => CopiedExtension = name;

    public Task<bool> SaveReportAsync(PreauSettings settings) => Task.FromResult(ReportWanted);

    public Task OpenPageAsync(Uri address) => OpenHelpAsync(address.AbsoluteUri);

    public Task OpenHelpAsync(string address)
    {
        Opened = address;
        return Task.CompletedTask;
    }

    public bool UpdateStarted { get; private set; }

    public void StartUpdate() => UpdateStarted = true;

    public void StartRemoval() => RemovalStarted = true;

    /// <summary>Faux : la personne a répondu « Non » à Windows.</summary>
    public bool ManagementAllowed { get; set; } = true;

    public bool StartManagement() => ManagementAllowed;

    public void ShowSignIn() => SignInShown = true;

    public static StoredCopy Copy(DateTime start, string mode, bool isOnKey, string student = Student.FirstId) =>
        new(start.ToString("s", System.Globalization.CultureInfo.InvariantCulture), new CopyRecord { Start = start, ModeName = mode, DeliveredToKey = isOnKey }, student);
}
