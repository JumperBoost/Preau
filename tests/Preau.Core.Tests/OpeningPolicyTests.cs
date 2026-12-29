using Preau.Core.Sessions;

namespace Preau.Core.Tests;

public sealed class OpeningPolicyTests
{
    private static readonly DateTimeOffset Now = new(new DateTime(2027, 1, 5, 10, 30, 0, DateTimeKind.Local));

    private static Opening Decide(bool open, TimeSpan ago) => OpeningPolicy.Decide(
        new SessionState { Start = Now - ago, LastActivity = Now - ago, CopyFolder = "x", ModeId = "controle", IsOpen = open },
        Now,
        TimeSpan.FromMinutes(30));

    [Fact]
    public void First_opening_is_new() => Assert.Equal(Opening.New, OpeningPolicy.Decide(null, Now, TimeSpan.FromMinutes(30)));

    [Fact]
    public void After_a_failure_the_same_day_the_work_continues() => Assert.Equal(Opening.ContinueAfterFailure, Decide(true, TimeSpan.FromHours(3)));

    [Fact]
    public void After_a_failure_the_day_before_the_sheet_is_new() => Assert.Equal(Opening.New, Decide(true, TimeSpan.FromHours(11)));

    [Theory]
    [InlineData(0, Opening.OfferPrevious)]
    [InlineData(30, Opening.OfferPrevious)]
    [InlineData(31, Opening.New)]
    [InlineData(-10, Opening.New)]
    public void A_finished_copy_can_be_taken_back_for_a_while(int minutes, Opening expected) =>
        Assert.Equal(expected, Decide(false, TimeSpan.FromMinutes(minutes)));
}
