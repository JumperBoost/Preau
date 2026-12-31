using Preau.App.Desk;
using Preau.Core.Checks;
using Preau.Core.Copies;
using Preau.Core.Link;
using Preau.Core.Locking;
using Preau.Core.Sessions;
using Preau.Core.Settings;

namespace Preau.App.Tests;

/// <summary>Un PC inventé pour Gestion et l'accès de l'élève.</summary>
internal sealed class FakePc : IDesk
{
    public List<Request> Requests { get; } = [];

    public List<string> Missing { get; } = [];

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

    public IReadOnlyList<UsbKey> Keys { get; set; } = [];

    public UsbKey? Delivered { get; private set; }

    public DeliveryProblem Problem { get; set; }

    public string? File { get; set; }

    public string? CopiedExtension { get; private set; }

    /// <summary>Faux : l'administrateur a fermé la fenêtre « Enregistrer sous ».</summary>
    public bool ReportWanted { get; set; } = true;

    public string? Opened { get; private set; }

    public bool SignInShown { get; private set; }

    public bool RemovalStarted { get; private set; }

    public string Version => "0.1.0";

    public SoftwareList Software { get; } = SoftwareList.LoadBuiltin();

    public static HealthReport Report(params CheckItem[] items) => new()
    {
        Time = FakeDesk.Morning.AddHours(-2),
        WindowsVersion = "26H2",
        PreauVersion = "0.1.0",
        SoftwareVersion = 1,
        Items = items,
    };

    public Task<Reply> SendAsync(Request request, TimeSpan? timeout = null)
    {
        Requests.Add(request);
        return Task.FromResult(Reply);
    }

    public bool IsInstalled(IReadOnlyList<string> paths) => !paths.Any(Missing.Contains);

    public IReadOnlyList<StoredCopy> ListCopies() => Copies;

    public void OpenCopy(string folder) => Opened = folder;

    public void OpenAllCopies() => Opened = "toutes";

    public Task<IReadOnlyList<UsbKey>> ListKeysAsync() => Task.FromResult(Keys);

    public Task<DeliveryResult> DeliverAsync(UsbKey key, StoredCopy copy, string studentName)
    {
        Delivered = key;
        if (Problem == DeliveryProblem.None)
        {
            Copies[Copies.IndexOf(copy)] = copy with { Record = copy.Record with { DeliveredToKey = true } };
        }

        return Task.FromResult(new DeliveryResult(Problem, "Copie"));
    }

    public void SaveSettings(PreauSettings settings) => Saved = settings;

    public Task<string?> ChooseFileAsync(bool withExtensions) => Task.FromResult(File);

    public void CopyExtension(string file, string name) => CopiedExtension = name;

    public Task<bool> SaveReportAsync(PreauSettings settings) => Task.FromResult(ReportWanted);

    public void OpenPage(Uri address) => Opened = address.AbsoluteUri;

    public bool UpdateStarted { get; private set; }

    public void StartUpdate() => UpdateStarted = true;

    public void StartRemoval() => RemovalStarted = true;

    public void StartManagement()
    {
    }

    public void ShowSignIn() => SignInShown = true;

    private static StoredCopy Copy(DateTime start, string mode, bool isOnKey) =>
        new(start.ToString("s", System.Globalization.CultureInfo.InvariantCulture), new CopyRecord { Start = start, ModeName = mode, DeliveredToKey = isOnKey });
}
