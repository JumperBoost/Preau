using Avalonia.Headless.XUnit;
using Preau.App.Removal;
using Preau.Core.Link;

namespace Preau.App.Tests;

public class RemovalFlowTests
{
    [AvaloniaFact]
    public async Task Copies_leave_first_and_the_program_last()
    {
        FakeMachine machine = new();
        RemovalFlow flow = new(machine);
        flow.Start();
        await SetupFlowTests.Press(flow, "Retirer Préau");
        Assert.Equal(["copies", "service", "Internet", "Software", "Account", "programme"], machine.Done);
        Assert.Equal("Préau est retiré", flow.Title);
        Assert.Contains("« Copies Préau (2) »", flow.Rows.Single(r => r.Title == "Copies").Text, StringComparison.Ordinal);
    }

    [AvaloniaFact]
    public async Task Copies_are_deleted_only_when_asked()
    {
        FakeMachine machine = new();
        RemovalFlow flow = new(machine);
        flow.Start();
        await SetupFlowTests.Press(flow.Rows[^1].Buttons[1]);
        await SetupFlowTests.Press(flow, "Retirer Préau");
        Assert.DoesNotContain("copies", machine.Done);
        Assert.DoesNotContain(flow.Rows, r => r.Title == "Copies");
    }

    [AvaloniaFact]
    public async Task A_failure_keeps_the_program_and_can_be_retried()
    {
        FakeMachine machine = new() { Refused = UndoStep.Software };
        RemovalFlow flow = new(machine);
        flow.Start();
        await SetupFlowTests.Press(flow, "Retirer Préau");
        Assert.DoesNotContain("programme", machine.Done);
        Assert.Equal("Une étape n'a pas abouti", flow.Title);
        await SetupFlowTests.Press(flow, "Copier le rapport");
        Assert.Contains("ÉCHEC", machine.Copied, StringComparison.Ordinal);

        machine.Refused = null;
        await SetupFlowTests.Press(flow, "Réessayer");
        Assert.Equal("programme", machine.Done[^1]);
        Assert.Single(machine.Done, "copies");
    }

    [AvaloniaFact]
    public async Task Only_the_last_step_is_done_again_when_the_program_resists()
    {
        FakeMachine machine = new() { ProgramResists = true };
        RemovalFlow flow = new(machine);
        flow.Start();
        await SetupFlowTests.Press(flow, "Retirer Préau");
        Assert.Equal("Une étape n'a pas abouti", flow.Title);
        machine.Done.Clear();
        machine.ProgramResists = false;
        await SetupFlowTests.Press(flow, "Réessayer");
        Assert.Equal(["programme"], machine.Done);
        Assert.Equal("Préau est retiré", flow.Title);
    }

    internal sealed class FakeMachine : IRemovalMachine
    {
        public List<string> Done { get; } = [];

        public UndoStep? Refused { get; set; }

        public bool ProgramResists { get; set; }

        public string? Copied { get; private set; }

        public int CountCopies() => 4;

        public Task<string> KeepCopiesAsync()
        {
            Done.Add("copies");
            return Task.FromResult("Documents/Copies Préau (2)");
        }

        public Task EnsureServiceAsync() => Note("service");

        public async Task<Reply> UndoAsync(UndoStep step)
        {
            if (step == Refused)
            {
                return Reply.Failure("Windows a refusé d'enlever une règle");
            }

            await Note(step.ToString());
            return Reply.Success;
        }

        public Task RemoveProgramAsync() => ProgramResists ? throw new IOException("Un fichier est ouvert") : Note("programme");

        public void OpenFolder(string path)
        {
        }

        public Task CopyTextAsync(string text)
        {
            Copied = text;
            return Task.CompletedTask;
        }

        public void Restart()
        {
        }

        private Task Note(string what)
        {
            Done.Add(what);
            return Task.CompletedTask;
        }
    }
}
