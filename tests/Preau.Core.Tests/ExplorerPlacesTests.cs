using Preau.Core.Locking;

namespace Preau.Core.Tests;

public class ExplorerPlacesTests
{
    [Theory]
    [InlineData(@"C:\Users\Examen\Desktop", true)]
    [InlineData(@"C:\Users\Examen\Documents\Chapitre 3", true)]
    [InlineData(@"c:\users\examen", true)]
    [InlineData(@"E:\", true)]
    [InlineData(@"E:\Users\Notes", true)]
    [InlineData("::{20D04FE0-3AEA-1069-A2D8-08002B30309D}", true)]
    [InlineData("::{645FF040-5081-101B-9F08-00AA002F954E}", true)]
    [InlineData(@"C:\", false)]
    [InlineData(@"C:\Windows\System32", false)]
    [InlineData(@"C:\Users", false)]
    [InlineData(@"C:\Users\Examen2", false)]
    [InlineData(@"C:\Users\Public\Documents", false)]
    [InlineData(@"C:\Users\Examen\AppData\Roaming", false)]
    [InlineData(@"\\localhost\C$\Windows", false)]
    [InlineData("::{26EE0668-A00A-44D7-9371-BEB064C98683}\\3\\::{7007ACC7-3202-11D1-AAD2-00805FC1270E}", false)]
    [InlineData("::{21EC2020-3AEA-1069-A2DD-08002B30309D}", false)]
    [InlineData("::{7B81BE6A-CE2B-4676-A29E-EB907A5126C5}", false)]
    [InlineData("::{D20EA4E1-3957-11D2-A40B-0C5020524153}", false)]
    [InlineData("::{4234D49B-0245-4DF3-B780-3893943456E1}", false)]
    public void Only_the_pupil_folders_and_the_keys_are_open(string place, bool allowed) =>
        Assert.Equal(allowed, ExplorerPlaces.IsAllowed(place, @"C:\", @"C:\Users\Examen"));
}
