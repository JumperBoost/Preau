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

    [Theory]
    [InlineData("26H2", "0.1.0", 1, false)]
    [InlineData("26H2", "0.1.0", 24, true)]
    [InlineData("27H2", "0.1.0", 1, true)]
    [InlineData("26H2", "0.1.1", 1, true)]
    public void The_pc_is_checked_again_when_something_changed(string windows, string preau, int hours, bool isOutdated) =>
        Assert.Equal(isOutdated, Report().IsOutdated(windows, preau, DateTimeOffset.UnixEpoch.AddHours(hours)));

    private static HealthReport Report(params CheckState[] states) => new()
    {
        Time = DateTimeOffset.UnixEpoch,
        WindowsVersion = "26H2",
        PreauVersion = "0.1.0",
        SoftwareVersion = 1,
        Items = [.. states.Select((s, i) => new CheckItem($"{i}", $"Logiciel {i}", s))],
    };
}
