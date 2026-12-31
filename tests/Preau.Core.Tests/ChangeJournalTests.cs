using Preau.Core.Changes;

namespace Preau.Core.Tests;

public sealed class ChangeJournalTests : IDisposable
{
    private readonly TemporaryFolder _folder = new();

    private string File => System.IO.Path.Combine(_folder.Path, "windows.json");

    public void Dispose() => _folder.Dispose();

    private static SystemChange Value(string name, string? previous) =>
        new() { Kind = ChangeKind.RegistryValue, Target = @"SOFTWARE\X", Name = name, Previous = previous };

    [Fact]
    public void The_first_recorded_value_wins()
    {
        ChangeJournal journal = new(File);
        journal.Record(Value("A", "avant Préau"));
        journal.Record(Value("a", "déjà changé"));

        Assert.Equal("avant Préau", Assert.Single(new ChangeJournal(File).Changes).Previous);
    }

    [Fact]
    public void Reverts_from_the_latest_and_keeps_what_failed()
    {
        ChangeJournal journal = new(File);
        journal.Record(Value("A", null));
        journal.Record(Value("B", null));
        journal.Record(Value("C", null));
        Reverter reverter = new("B");

        RevertFailure failure = Assert.Single(journal.Revert(reverter));

        Assert.Equal("B", failure.Change.Name);
        Assert.Equal(["C", "B", "A"], reverter.Seen);
        Assert.Equal("B", Assert.Single(new ChangeJournal(File).Changes).Name);
        Assert.Empty(journal.Revert(new Reverter()));
        Assert.Empty(new ChangeJournal(File).Changes);
    }

    [Fact]
    public void A_change_that_could_not_be_written_is_not_recorded()
    {
        ChangeJournal journal = new(File);
        Directory.CreateDirectory(File); // Un dossier à la place du fichier : l'écriture échoue, comme sur un disque plein.
        Assert.ThrowsAny<Exception>(() => journal.Record(Value("A", "avant")));

        Assert.False(journal.IsRecorded(Value("A", "avant")));
        Directory.Delete(File);
        journal.Record(Value("A", "avant"));
        Assert.Single(new ChangeJournal(File).Changes);
    }

    [Fact]
    public void Refuses_to_forget_when_the_file_is_damaged()
    {
        System.IO.File.WriteAllText(File, "{");

        Assert.Throws<InvalidDataException>(() => new ChangeJournal(File));
    }

    private sealed class Reverter(string? failing = null) : IChangeReverter
    {
        public List<string> Seen { get; } = [];

        public void Revert(SystemChange change)
        {
            Seen.Add(change.Name!);
            if (change.Name == failing)
            {
                throw new InvalidOperationException("Accès refusé");
            }
        }
    }
}
