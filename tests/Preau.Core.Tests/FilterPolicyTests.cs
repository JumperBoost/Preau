using System.Xml.Linq;
using Preau.Core.Aids;
using Preau.Core.Locking;
using Preau.Core.Settings;

namespace Preau.Core.Tests;

public class FilterPolicyTests
{
    private const string Sid = "S-1-5-21-1-2-3-1001";
    private static readonly AidCatalog Catalog = AidCatalog.LoadBuiltin();
    private static readonly SoftwareList Software = SoftwareList.LoadBuiltin();

    private static FilterPolicy Build(string modeId) =>
        FilterPolicy.Build(Sid, Software, Catalog, PreauSettings.DefaultModes.Single(m => m.Id == modeId).Aids);

    private static XElement[] Rules(IEnumerable<FilterRule> rules, string who, string action) =>
        [.. rules.Select(r => XElement.Parse(r.Xml)).Where(r => (string?)r.Attribute("UserOrGroupSid") == who && (string?)r.Attribute("Action") == action)];

    private static string[] DeniedPaths(FilterPolicy policy) =>
        [.. Rules(policy.Programs, Sid, "Deny").Select(r => (string)r.Element("Conditions")!.Element("FilePathCondition")!.Attribute("Path")!)];

    private static string[] Exceptions(FilterPolicy policy) =>
        [.. Rules(policy.Programs, Sid, "Deny").Single(r => r.Element("Exceptions") is not null)
            .Descendants("Exceptions").Elements().Select(e => (string)e.Attribute("Path")!)];

    [Fact]
    public void Other_accounts_keep_everything()
    {
        FilterPolicy policy = Build("controle");

        Assert.Equal("*", (string)Rules(policy.Programs, "S-1-1-0", "Allow").Single().Descendants("FilePathCondition").Single().Attribute("Path")!);
        Assert.Single(Rules(policy.StoreApps, "S-1-1-0", "Allow"));
        Assert.All(policy.Programs.Concat(policy.StoreApps), r => Assert.Contains((string)XElement.Parse(r.Xml).Attribute("UserOrGroupSid")!, new[] { Sid, "S-1-1-0" }));
    }

    [Fact]
    public void Edge_opens_only_when_the_mode_has_the_pdf_aid()
    {
        const string edge = @"%PROGRAMFILES%\Microsoft\Edge\Application\msedge.exe";

        Assert.Contains(edge, Exceptions(Build("controle")));
        Assert.DoesNotContain(edge, Exceptions(Build("sans-correcteur")));
    }

    [Fact]
    public void Windows_aid_is_blocked_when_the_mode_does_not_have_it()
    {
        const string magnifier = @"%SYSTEM32%\Magnify.exe";

        Assert.DoesNotContain(magnifier, DeniedPaths(Build("controle")));
        Assert.Contains(magnifier, DeniedPaths(Build("sans-correcteur")));
    }

    [Fact]
    public void Calculator_is_blocked_everywhere_until_a_mode_allows_it()
    {
        Assert.Contains(@"%SYSTEM32%\calc.exe", DeniedPaths(Build("controle")));
        Assert.Contains(@"%SYSTEM32%\calc.exe", DeniedPaths(Build("sans-correcteur")));

        FilterPolicy allowed = FilterPolicy.Build(Sid, Software, Catalog, [AidIds.Calculator]);
        Assert.DoesNotContain(@"%SYSTEM32%\calc.exe", DeniedPaths(allowed));
        Assert.Contains(allowed.StoreApps, r => r.Xml.Contains("MICROSOFT.WINDOWSCALCULATOR", StringComparison.Ordinal));
    }

    [Fact]
    public void Same_mode_gives_the_same_rules()
    {
        Assert.Equal(Build("maths").Programs, Build("maths").Programs);
        Assert.Distinct(Build("maths").Programs.Select(r => r.Id));
    }

    [Theory]
    [InlineData("C:/Users/Public/x.exe")]
    [InlineData("%ProgramFiles%/*")]
    [InlineData("%ProgramFiles%/X/../*")]
    public void Software_list_refuses_a_place_the_pupil_can_write_to(string path)
    {
        string json = $$"""{ "version": 2, "allowed": [{ "name": "X", "paths": ["{{path}}"] }], "blockedPaths": [], "allowedPublishers": [] }""";
        using MemoryStream stream = new(System.Text.Encoding.UTF8.GetBytes(json));

        Assert.Throws<InvalidDataException>(() => SoftwareList.Read(stream));
    }

    [Fact]
    public void What_windows_opens_for_itself_is_not_offered_to_the_student() =>
        Assert.DoesNotContain(Build("controle").Programs, r => r.Xml.Contains("EdgeWebView", StringComparison.OrdinalIgnoreCase));

    /// <summary>La boîte à outils de PDF24 ne s'ouvrait pas : elle dessine sa fenêtre avec WebView2.</summary>
    [Fact]
    public void An_added_software_can_draw_its_window()
    {
        const string webView = @"%PROGRAMFILES%\Microsoft\EdgeWebView\Application\*";
        Aid tool = new() { Id = "outil", Name = "Outil", Description = "Logiciel ajouté", Kind = AidKind.Program, Paths = ["%ProgramFiles%/Outil/*"] };
        AidCatalog catalog = Catalog.With([tool]);

        Assert.Contains(webView, Exceptions(FilterPolicy.Build(Sid, Software, catalog, [tool.Id])));
        Assert.DoesNotContain(webView, Exceptions(FilterPolicy.Build(Sid, Software, catalog, [])));
    }

    [Theory]
    [InlineData(@"C:\Windows\System32\svchost.exe", true)]
    [InlineData(@"C:\Windows\System32\cmd.exe", false)]
    [InlineData(@"C:\Windows\SysWOW64\cmd.exe", false)]
    [InlineData(@"C:\Windows\System32\WindowsPowerShell\v1.0\powershell.exe", false)]
    [InlineData(@"C:\Windows\System32\Magnify.exe", true)]
    [InlineData(@"C:\Program Files (x86)\Microsoft\Edge\Application\msedge.exe", true)]
    [InlineData(@"C:\Program Files\LibreOffice\program\soffice.exe", true)]
    [InlineData(@"C:\Program Files\LibreOffice\program\soffice.bin", true)]
    [InlineData(@"C:\Program Files\LibreOffice\program\python.exe", false)]
    [InlineData(@"C:\Program Files\Preau\Preau.exe", true)]
    [InlineData(@"C:\Program Files\Mozilla Firefox\firefox.exe", false)]
    [InlineData(@"C:\Program Files\WindowsApps\Microsoft.WindowsCalculator_11.2_x64__8wekyb3d8bbwe\CalculatorApp.exe", false)]
    [InlineData(@"C:\Program Files\WindowsApps\MicrosoftWindows.Client.CBS_1000.1_x64__cw5n1h2txyewy\SearchHost.exe", true)]
    [InlineData(@"C:\Program Files\WindowsApps\MicrosoftWindows.Client.WebExperience_525.1_x64__cw5n1h2txyewy\Dashboard\Widgets.exe", false)]
    [InlineData(@"C:\Program Files (x86)\Microsoft\EdgeWebView\Application\152.0.4191.66\msedgewebview2.exe", true)]
    [InlineData(@"C:\Windows\System32\fsquirt.exe", false)]
    [InlineData(@"C:\Users\Examen\Desktop\jeu.exe", false)]
    public void Already_open_programs_follow_the_same_rules(string program, bool allowed)
    {
        ProgramRules rules = new(Build("controle"), @"C:\Windows", [@"C:\Program Files", @"C:\Program Files (x86)"]);

        Assert.Equal(allowed, rules.IsAllowed(program));
    }

    [Theory]
    [InlineData(@"C:\Windows\explorer.exe", true)]
    [InlineData(@"C:\Windows\System32\osk.exe", true)]
    [InlineData(@"C:\Windows\System32\Magnify.exe", true)]
    [InlineData(@"C:\Windows\ImmersiveControlPanel\SystemSettings.exe", true)]
    [InlineData(@"C:\Windows\SystemApps\ShellExperienceHost_cw5n1h2txyewy\ShellExperienceHost.exe", true)]
    [InlineData(@"C:\Program Files\LibreOffice\program\soffice.bin", true)]
    [InlineData(@"C:\Windows\System32\dxdiag.exe", false)]
    [InlineData(@"C:\Windows\System32\rundll32.exe", false)]
    [InlineData(@"C:\Windows\System32\un-outil-de-demain.exe", false)]
    public void A_window_of_Windows_must_be_expected(string program, bool allowed)
    {
        ProgramRules rules = new(Build("controle"), @"C:\Windows", [@"C:\Program Files", @"C:\Program Files (x86)"]);

        Assert.Equal(allowed, rules.CanShowWindow(program));
    }

    [Theory]
    [InlineData(@"C:\Program Files (x86)\Microsoft\Edge\Application\159.0.4402.78\cookie_exporter.exe", "controle", true)]
    [InlineData(@"C:\Program Files (x86)\Microsoft\Edge\Application\159.0.4402.78\cookie_exporter.exe", "sans-correcteur", false)]
    [InlineData(@"C:\Program Files\Mozilla Firefox\firefox.exe", "controle", false)]
    [InlineData(@"C:\Windows\System32\dxdiag.exe", "controle", false)]
    [InlineData(@"C:\Users\Examen\Desktop\jeu.exe", "controle", false)]
    public void The_pupil_is_not_told_about_a_part_of_an_allowed_program(string program, string mode, bool isPart)
    {
        ProgramRules rules = new(Build(mode), @"C:\Windows", [@"C:\Program Files", @"C:\Program Files (x86)"]);

        Assert.False(rules.IsAllowed(program));
        Assert.Equal(isPart, rules.IsPartOfAllowed(program));
    }

    /// <summary>GeoGebra.exe lance « javaw.exe » et s'arrête : c'est lui qui montre la fenêtre.</summary>
    [Theory]
    [InlineData(@"C:\Program Files (x86)\GeoGebra 5.4\GeoGebra.exe", true)]
    [InlineData(@"C:\Program Files (x86)\GeoGebra 5.4\jre\bin\javaw.exe", true)]
    [InlineData(@"C:\Program Files (x86)\GeoGebra 5.4\jre\bin\java.exe", false)]
    [InlineData(@"C:\Program Files (x86)\GeoGebra 5.4\uninstaller.exe", false)]
    [InlineData(@"C:\Program Files (x86)\Java\jre\bin\javaw.exe", false)]
    public void GeoGebra_opens_whatever_its_version(string program, bool allowed)
    {
        string[] programFiles = [@"C:\Program Files", @"C:\Program Files (x86)"];
        ProgramRules with = new(FilterPolicy.Build(Sid, Software, Catalog, [AidIds.GeoGebra]), @"C:\Windows", programFiles);
        ProgramRules without = new(Build("maths"), @"C:\Windows", programFiles);

        Assert.Equal(allowed, with.CanShowWindow(program));
        Assert.False(without.IsAllowed(program));
    }

    [Fact]
    public void A_tool_that_Windows_starts_by_itself_is_closed_instead_of_refused() =>
        Assert.DoesNotContain(Build("controle").BlockedPaths, p => p.Contains("fsquirt", StringComparison.OrdinalIgnoreCase));
}
