using Preau.Core.Checks;

namespace Preau.Core.Tests;

public class PrivacyTests
{
    [Theory]
    [InlineData(@"C:\Users\Camille Martin\Desktop\Ma copie.odt", @"C:\Users\(caché)\Desktop\Ma copie.odt")]
    [InlineData("La copie de camille martin est prête", "La copie de (caché) est prête")]
    [InlineData("PC-MAISON répond", "(caché) répond")]
    [InlineData("Leon et Leonard", "(caché) et Leonard")]
    [InlineData("Rien de personnel", "Rien de personnel")]
    public void Names_never_leave_the_pc(string text, string expected) =>
        Assert.Equal(expected, Privacy.Hide(text, ["Camille Martin", "PC-MAISON", "Leon", "", " "]));
}
