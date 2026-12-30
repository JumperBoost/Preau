using Avalonia.Headless.XUnit;
using Preau.App.Kit;
using Preau.App.Setup;
using Preau.App.Sheets;
using Preau.Core.Checks;
using Preau.Core.Link;
using Preau.Windows.Install;

namespace Preau.App.Tests;

public class SetupFlowTests
{
    [AvaloniaFact]
    public async Task Walks_through_the_four_steps()
    {
        FakePc pc = new();
        FakeKit kit = new();
        SetupFlow flow = new(pc, kit);
        await flow.StartAsync();
        Assert.Equal("Ce PC convient", flow.Title);

        await Press(flow, "Continuer");
        flow.Password = "secret";
        await Press(flow, "Créer le compte");
        Assert.True(pc.ServiceInstalled);
        Assert.Equal("secret", pc.Requests.Single(r => r.Kind == RequestKind.CreateAccount).Password);
        Assert.Equal("", flow.Password);
        Assert.Equal("Remplir la trousse", flow.Title);

        await Press(flow.Rows.Single(r => r.Title == "LibreOffice").Buttons.Single());
        Assert.Equal(["libreoffice"], kit.Installed);
        Assert.Equal("coche", flow.Rows.Single(r => r.Title == "LibreOffice").Picture);

        await Press(flow, "Continuer");
        Assert.Equal("Tout marche", flow.Title);
        Assert.Contains(flow.Rows, r => r.Text == "Grammalecte");
        bool finished = false;
        flow.Finished += (_, _) => finished = true;
        await Press(flow, "Terminer");
        Assert.True(finished);
        Assert.False(pc.Abandoned);
    }

    [AvaloniaFact]
    public async Task Old_windows_cannot_continue()
    {
        FakePc pc = new() { Facts = FakePc.Good with { Build = 26100, Version = "24H2" } };
        SetupFlow flow = new(pc, new FakeKit());
        await flow.StartAsync();
        Assert.DoesNotContain(flow.Buttons, b => b.Label == "Continuer");
        await Press(flow, "Annuler");
        Assert.True(pc.Abandoned);
    }

    [AvaloniaFact]
    public async Task An_existing_account_is_explained_and_can_be_retried()
    {
        FakePc pc = new() { AccountFailure = "Un compte « Examen » existe déjà sur ce PC." };
        SetupFlow flow = new(pc, new FakeKit());
        await flow.StartAsync();
        await Press(flow, "Continuer");
        await Press(flow, "Créer le compte");
        Assert.Equal(pc.AccountFailure, flow.Note);
        Assert.True(flow.CanLeave);

        pc.AccountFailure = null;
        await Press(flow, "Créer le compte");
        Assert.Equal("Remplir la trousse", flow.Title);
    }

    [AvaloniaFact]
    public async Task A_failed_download_says_so_and_can_be_retried()
    {
        FakeKit kit = new() { Failure = new HttpRequestException("DNS") };
        SetupFlow flow = new(new FakePc { AlreadyInstalled = true }, kit);
        await flow.StartAsync();
        await Press(flow, "Continuer");
        SheetRow office = flow.Rows.Single(r => r.Title == "LibreOffice");
        await Press(office.Buttons.Single());
        Assert.Equal("croix", office.Picture);
        Assert.Contains("Vérifier Internet", flow.Note, StringComparison.Ordinal);
        Assert.Single(office.Buttons);
        Assert.Contains(flow.Buttons, b => b.Label == "Continuer");
    }

    [AvaloniaFact]
    public async Task A_broken_filter_is_not_called_a_success()
    {
        FakePc pc = new() { AlreadyInstalled = true };
        pc.Items.Add(new CheckItem("cmd.exe", "cmd.exe", CheckState.Open));
        SetupFlow flow = new(pc, new FakeKit());
        await flow.StartAsync();
        await Press(flow, "Continuer");
        await Press(flow, "Continuer");
        Assert.Equal("Il reste quelque chose à régler", flow.Title);
        Assert.DoesNotContain(flow.Buttons, b => b.Label == "Terminer");
    }

    internal static Task Press(SheetFlow flow, string label) => Press(flow.Buttons.Single(b => b.Label == label));

    internal static Task Press(SheetButton button) => button.Command.ExecuteAsync(null);

    internal sealed class FakePc : ISetupMachine
    {
        public static WindowsFacts Good { get; } = new("Famille", "25H2", 26200, 118L << 30, SmartAppControl.Off);

        public WindowsFacts Facts { get; set; } = Good;

        public bool AlreadyInstalled { get; set; }

        public string? AccountFailure { get; set; }

        public bool ServiceInstalled { get; private set; }

        public bool Abandoned { get; private set; }

        public List<Request> Requests { get; } = [];

        public List<CheckItem> Items { get; } =
        [
            new(CheckIds.Internet, "Internet", CheckState.Ok),
            new(CheckIds.Copies, "Copies", CheckState.Ok),
            new("grammalecte", "Grammalecte", CheckState.Missing, "grammalecte"),
        ];

        public WindowsFacts ReadFacts() => Facts;

        public Task InstallServiceAsync()
        {
            ServiceInstalled = true;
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
                _ => new Reply { Ok = true, Installed = AlreadyInstalled },
            });
        }

        public void Open(string address)
        {
        }

        public void OpenManagement()
        {
        }

        public void Abandon() => Abandoned = true;
    }

    internal sealed class FakeKit : IKit
    {
        public List<string> Installed { get; } = [];

        public Exception? Failure { get; set; }

        public string? File { get; set; }

        public Task<IReadOnlyList<KitEntry>> ListAsync() => Task.FromResult<IReadOnlyList<KitEntry>>(
        [
            new("libreoffice", "LibreOffice", "Écrire, avec le correcteur", Installed.Contains("libreoffice"), KitAction.Install),
            new("lecture-vocale", "Voix haute", "Voix française, hors ligne", true, KitAction.OpenSettings),
            new("grammalecte", "Grammalecte", "Grammaire, dans LibreOffice", true, KitAction.Install),
            new("lirecouleur", "Syllabes en couleur", "LireCouleur, dans LibreOffice", false, KitAction.Install),
            new("cartable-fantastique", "Cartable Fantastique", "Fractions, opérations posées, tableaux", Installed.Contains("cartable-fantastique"), KitAction.ChooseFile),
        ]);

        public Task InstallAsync(string id, IProgress<double> progress)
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
