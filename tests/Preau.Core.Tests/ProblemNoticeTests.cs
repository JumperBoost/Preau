using Preau.Core.Checks;

namespace Preau.Core.Tests;

public class ProblemNoticeTests
{
    [Fact]
    public void Nothing_is_said_when_an_aid_was_never_installed() =>
        Assert.Null(ProblemNotice.From(Report(CheckState.Ok, CheckState.Missing, CheckState.Open)));

    [Fact]
    public void One_problem_is_named() =>
        Assert.StartsWith("Logiciel 1 ne marche plus", ProblemNotice.From(Report(CheckState.Ok, CheckState.Blocked))!.Title, StringComparison.Ordinal);

    [Fact]
    public void Several_problems_are_listed() =>
        Assert.Equal("Logiciel 0, Logiciel 1", ProblemNotice.From(Report(CheckState.Blocked, CheckState.Failed))!.Text);

    private static HealthReport Report(params CheckState[] states) => new()
    {
        Time = DateTimeOffset.UnixEpoch,
        WindowsVersion = "26H2",
        PreauVersion = "0.1.0",
        SoftwareVersion = 1,
        Items = [.. states.Select((s, i) => new CheckItem($"{i}", $"Logiciel {i}", s))],
    };
}
