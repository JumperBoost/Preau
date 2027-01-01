using Preau.Core.Link;

namespace Preau.Core.Tests;

public class PageAddressTests
{
    private const string Help = @"C:\Program Files\Preau\Aide";

    [Theory]
    [InlineData("https://github.com/JumperBoost/Preau")]
    [InlineData("file:///C:/Program%20Files/Preau/Aide/gestion.html?font=OpenDyslexic&theme=Dark&spaced#modes")]
    public void A_site_and_the_help_open_with_their_whole_address(string address) => Assert.Equal(address, PageAddress.Check(address, Help));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("eleve.html")]
    [InlineData("http://exemple.fr")]
    [InlineData("ms-settings:otherusers")]
    [InlineData("file:///C:/Windows/System32/cmd.exe")]
    [InlineData("file:///C:/Program%20Files/Preau/Aide/../Preau.exe")]
    [InlineData("file:///C:/Program%20Files/Preau/Aide-autre/page.html")]
    public void Anything_else_is_refused(string? address) => Assert.Null(PageAddress.Check(address, Help));

    [Fact]
    public void An_address_cannot_add_an_option_to_the_browser() =>
        Assert.DoesNotContain('"', PageAddress.Check("https://exemple.fr/\" --option \"", Help)!);
}
