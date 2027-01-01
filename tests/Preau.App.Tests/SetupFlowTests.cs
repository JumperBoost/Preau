using Avalonia.Headless.XUnit;
using Preau.App.Kit;
using Preau.App.Setup;
using Preau.App.Sheets;
using Preau.Core.Checks;
using Preau.Core.Link;
using Preau.Windows.Accounts;
using Preau.Windows.Install;

namespace Preau.App.Tests;

public class SetupFlowTests
{
    [AvaloniaFact]
    public async Task Nothing_changes_before_the_install_button()
    {
        FakePc pc = new();
        FakeKit kit = new();
        SetupFlow flow = new(pc, kit);
        await flow.StartAsync();
        Assert.Equal("Ce PC convient", flow.Title);
        await Press(flow, "Continuer");
        Row(flow, "Mot de passe").Password = "secret";
        await Press(flow, "Continuer");
        Assert.Equal("Remplir la trousse", flow.Title);
        Assert.True(Row(flow, "LibreOffice").IsChecked);
        Assert.Null(Row(flow, "Grammalecte").IsChecked);
        Row(flow, "LireCouleur").IsChecked = false;
        await Press(flow, "Continuer");

        Assert.Equal("Prêt à installer", flow.Title);
        Assert.Null(flow.Note);
        Assert.Empty(pc.Requests);
        Assert.Empty(kit.Installed);
        Assert.False(pc.ProgramInstalled);

        bool finished = false;
        flow.Finished += (_, _) => finished = true;
        await Press(flow, "Annuler");
        Assert.True(finished);
        Assert.False(pc.ProgramInstalled);
    }

    [AvaloniaFact]
    public async Task The_install_button_does_everything_chosen()
    {
        FakePc pc = new();
        FakeKit kit = new() { File = "Cartable.oxt" };
        SetupFlow flow = new(pc, kit);
        await GoToSummaryAsync(flow, async () =>
        {
            Row(flow, "LireCouleur").IsChecked = false;
            await Press(Row(flow, "Cartable Fantastique").Buttons.Single());
        });
        await Press(flow, "Installer");

        Assert.True(pc.ProgramInstalled);
        Request account = pc.Requests.Single(r => r.Kind == RequestKind.CreateAccount);
        Assert.Equal(("secret", "S-1-5-21-2"), (account.Password, account.StudentAccount));
        Assert.Equal(["libreoffice", "cartable-fantastique"], kit.Installed);
        Assert.Equal("Préau est installé", flow.Title);
        Assert.Null(flow.Note);
        Assert.All(flow.Rows, r => Assert.Equal("coche", r.Picture));
        Assert.EndsWith("Grammalecte", flow.Rows[^1].Text, StringComparison.Ordinal);
        Assert.True(flow.CanLeave);
        await Press(flow, "Ouvrir Gestion");
        Assert.True(pc.ManagementOpened);
    }

    [AvaloniaFact]
    public async Task The_administrator_says_which_account_is_the_pupils()
    {
        FakePc pc = new();
        pc.Accounts.Add(new WindowsAccount("S-1-5-21-3", "Alix", IsAdministrator: false));
        SetupFlow flow = new(pc, new FakeKit());
        await flow.StartAsync();
        await Press(flow, "Continuer");
        SheetRow row = Row(flow, "Compte habituel de l'élève");
        Assert.Equal("Plus tard", row.Buttons.Single(b => b.IsSelected).Label); // Deux comptes possibles : Préau ne devine pas.

        await Press(row.Buttons.Single(b => b.Label == "Alix"));
        Assert.Equal("Alix", row.Buttons.Single(b => b.IsSelected).Label);
        await Press(flow, "Continuer");
        await Press(flow, "Continuer");
        Assert.Contains("Alix", Row(flow, "Espace de l'élève").Text, StringComparison.Ordinal);
        await Press(flow, "Installer");
        Assert.Equal("S-1-5-21-3", pc.Requests.Single(r => r.Kind == RequestKind.CreateAccount).StudentAccount);
    }

    [AvaloniaFact]
    public async Task Old_windows_cannot_continue()
    {
        FakePc pc = new() { Facts = FakePc.Good with { Build = 26100, Version = "24H2" } };
        SetupFlow flow = new(pc, new FakeKit());
        await flow.StartAsync();
        Assert.DoesNotContain(flow.Buttons, b => b.Label == "Continuer");
    }

    [AvaloniaFact]
    public async Task Someone_elses_account_is_never_taken()
    {
        FakePc pc = new() { Facts = FakePc.Good with { Account = ExamAccountState.NameTaken } };
        SetupFlow flow = new(pc, new FakeKit());
        await flow.StartAsync();
        Assert.DoesNotContain(flow.Buttons, b => b.Label == "Continuer");

        pc.Facts = FakePc.Good;
        await Press(flow, "Vérifier à nouveau");
        Assert.Contains(flow.Buttons, b => b.Label == "Continuer");
    }

    [AvaloniaFact]
    public async Task A_newer_version_is_offered()
    {
        FakePc pc = new() { Newer = new Version(0, 2, 0) };
        SetupFlow flow = new(pc, new FakeKit());
        await flow.StartAsync();
        Assert.Contains("0.2.0", flow.Rows[0].Text, StringComparison.Ordinal);
        Assert.Single(flow.Rows[0].Buttons);
    }

    [AvaloniaFact]
    public async Task An_account_already_there_is_kept()
    {
        FakePc pc = new() { Facts = FakePc.Good with { Account = ExamAccountState.Ready } };
        SetupFlow flow = new(pc, new FakeKit());
        await flow.StartAsync();
        await Press(flow, "Continuer");
        Assert.Equal("Remplir la trousse", flow.Title);
        await Press(flow, "Continuer");
        await Press(flow, "Installer");
        Assert.DoesNotContain(pc.Requests, r => r.Kind == RequestKind.CreateAccount);
    }

    [AvaloniaFact]
    public async Task A_failed_account_stops_everything_and_can_be_retried()
    {
        FakePc pc = new() { AccountFailure = "Windows refuse ce mot de passe." };
        FakeKit kit = new();
        SetupFlow flow = new(pc, kit);
        await GoToSummaryAsync(flow);
        await Press(flow, "Installer");
        Assert.Contains(pc.AccountFailure, flow.Text, StringComparison.Ordinal);
        Assert.Empty(kit.Installed);
        Assert.True(flow.CanLeave);

        pc.AccountFailure = null;
        await Press(flow, "Réessayer");
        Assert.Equal("Préau est installé", flow.Title);
        Assert.Null(flow.Note);
    }

    [AvaloniaFact]
    public async Task A_failed_download_does_not_stop_the_rest()
    {
        FakePc pc = new();
        FakeKit kit = new() { Failure = new InvalidOperationException("Le téléchargement n'a pas abouti.") };
        SetupFlow flow = new(pc, kit);
        await GoToSummaryAsync(flow);
        await Press(flow, "Installer");
        Assert.Contains(pc.Requests, r => r.Kind == RequestKind.Check);
        SheetRow office = Row(flow, "LibreOffice");
        Assert.Equal("croix", office.Picture);

        kit.Failure = null;
        await Press(office.Buttons.Single());
        Assert.Equal("coche", office.Picture);
        Assert.Empty(office.Buttons);
        Assert.Contains("libreoffice", kit.Installed);
    }

    [AvaloniaFact]
    public async Task Without_libreoffice_the_summary_says_so()
    {
        SetupFlow flow = new(new FakePc(), new FakeKit());
        await GoToSummaryAsync(flow, () =>
        {
            Row(flow, "LibreOffice").IsChecked = false;
            return Task.CompletedTask;
        });
        Assert.Contains("LibreOffice", flow.Note, StringComparison.Ordinal);
    }

    [AvaloniaFact]
    public async Task A_broken_filter_is_not_called_a_success()
    {
        FakePc pc = new();
        pc.Items.Add(new CheckItem("cmd.exe", "cmd.exe", CheckState.Open));
        SetupFlow flow = new(pc, new FakeKit());
        await GoToSummaryAsync(flow);
        await Press(flow, "Installer");
        Assert.NotEqual("Préau est installé", flow.Title);
        Assert.Contains("cmd.exe", flow.Rows[^1].Text, StringComparison.Ordinal);
    }

    private static async Task GoToSummaryAsync(SetupFlow flow, Func<Task>? choose = null)
    {
        await flow.StartAsync();
        await Press(flow, "Continuer");
        Row(flow, "Mot de passe").Password = "secret";
        await Press(flow, "Continuer");
        if (choose is not null)
        {
            await choose();
        }

        await Press(flow, "Continuer");
        Assert.Equal("Prêt à installer", flow.Title);
    }

    private static SheetRow Row(SheetFlow flow, string title) => flow.Rows.Single(r => r.Title == title);

    internal static Task Press(SheetFlow flow, string label) => Press(flow.Buttons.Single(b => b.Label == label));

    internal static Task Press(SheetButton button) => button.Command.ExecuteAsync(null);

    internal sealed class FakePc : ISetupMachine
    {
        public static WindowsFacts Good { get; } = new("Famille", "25H2", 26200, 118L << 30, SmartAppControl.Off);

        public WindowsFacts Facts { get; set; } = Good;

        public Version? Newer { get; set; }

        public string? AccountFailure { get; set; }

        public bool ProgramInstalled { get; private set; }

        public bool ManagementOpened { get; private set; }

        public string Version => "0.1.0";

        public List<Request> Requests { get; } = [];

        public List<CheckItem> Items { get; } =
        [
            new(CheckIds.Internet, "Internet", CheckState.Ok),
            new(CheckIds.Copies, "Copies", CheckState.Ok),
            new("grammalecte", "Grammalecte", CheckState.Missing, "grammalecte"),
        ];

        public WindowsFacts ReadFacts() => Facts;

        public List<WindowsAccount> Accounts { get; } = [new("S-1-5-21-1", "Parent", IsAdministrator: true), new("S-1-5-21-2", "Camille", IsAdministrator: false)];

        public IReadOnlyList<WindowsAccount> ListAccounts() => Accounts;

        public Task<Version?> FindNewerVersionAsync() => Task.FromResult(Newer);

        public Task InstallProgramAsync()
        {
            ProgramInstalled = true;
            return Task.CompletedTask;
        }

        public Task<Reply> SendAsync(Request request, TimeSpan timeout)
        {
            Requests.Add(request);
            return Task.FromResult(request.Kind switch
            {
                RequestKind.CreateAccount when AccountFailure is not null => Reply.Failure(AccountFailure),
                RequestKind.Check => new Reply
                {
                    Ok = true,
                    Report = new HealthReport { Time = FakeDesk.Morning, WindowsVersion = "25H2", PreauVersion = "0.1.0", SoftwareVersion = 1, Items = Items },
                },
                _ => new Reply { Ok = true, Installed = true },
            });
        }

        public void Open(string address)
        {
        }

        public void OpenManagement() => ManagementOpened = true;
    }

    internal sealed class FakeKit : IKit
    {
        public List<string> Installed { get; } = [];

        public Exception? Failure { get; set; }

        public string? File { get; set; }

        public Task<IReadOnlyList<KitEntry>> ListAsync() => Task.FromResult<IReadOnlyList<KitEntry>>(
        [
            new("libreoffice", "LibreOffice", "Écrire, avec le correcteur", Installed.Contains("libreoffice"), KitAction.Install),
            new("voix", "Voix française", "Hors ligne, pour le bouton Lire", true, KitAction.OpenSettings),
            new("grammalecte", "Grammalecte", "Grammaire, dans LibreOffice", true, KitAction.Install),
            new("lirecouleur", "LireCouleur", "Syllabes en couleur, dans LibreOffice", Installed.Contains("lirecouleur"), KitAction.Install),
            new("cartable-fantastique", "Cartable Fantastique", "Fractions, opérations posées, tableaux", Installed.Contains("cartable-fantastique"), KitAction.ChooseFile),
        ]);

        public Task InstallAsync(string id, IProgress<string> progress)
        {
            if (Failure is not null)
            {
                return Task.FromException(Failure);
            }

            Installed.Add(id);
            return Task.CompletedTask;
        }

        public Task<string?> ChooseFileAsync() => Task.FromResult(File);

        public Task ImportAsync(string id, string file)
        {
            Installed.Add(id);
            return Task.CompletedTask;
        }

        public void OpenSettings()
        {
        }
    }
}
