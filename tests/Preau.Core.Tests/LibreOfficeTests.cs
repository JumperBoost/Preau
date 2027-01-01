using System.IO.Compression;
using System.Xml.Linq;
using Preau.Core.Copies;
using Preau.Core.LibreOffice;

namespace Preau.Core.Tests;

public sealed class LibreOfficeTests
{
    private static readonly XNamespace Oor = "http://openoffice.org/2001/registry";

    private static Dictionary<string, string> Settings(bool spellChecker) =>
        XDocument.Parse(ProfileSettings.Build(new ProfileOptions { SpellChecker = spellChecker, SpellingLocales = ["fr-FR", "fr-SN"], WorkFolder = @"C:\Users\Examen\Downloads" }))
            .Root!.Elements("item")
            .ToDictionary(
                i => $"{i.Attribute(Oor + "path")!.Value}/{i.Element("prop")!.Attribute(Oor + "name")!.Value}",
                i => i.Element("prop")!.Element("value")!.Value);

    [Fact]
    public void Documents_are_saved_every_minute_in_every_mode()
    {
        foreach (bool spellChecker in new[] { true, false })
        {
            Dictionary<string, string> settings = Settings(spellChecker);
            Assert.Equal("true", settings["/org.openoffice.Office.Recovery/AutoSave/UserAutoSaveEnabled"]);
            Assert.Equal("1", settings["/org.openoffice.Office.Recovery/AutoSave/TimeIntervall"]);
        }
    }

    [Fact]
    public void LibreOffice_opens_nothing_over_the_copy()
    {
        Dictionary<string, string> settings = Settings(true);
        Assert.Equal("false", settings["/org.openoffice.Setup/Product/WhatsNew"]);
        Assert.Equal("false", settings["/org.openoffice.Office.Common/Misc/ShowTipOfTheDay"]);
    }

    [Fact]
    public void Without_spell_checker_nothing_helps_with_spelling()
    {
        Dictionary<string, string> settings = Settings(false);
        Assert.Equal("false", settings["/org.openoffice.Office.Linguistic/SpellChecking/IsSpellAuto"]);
        Assert.Equal("false", settings["/org.openoffice.Office.Writer/AutoFunction/Completion/Enable"]);
        Assert.Equal("", settings["/org.openoffice.Office.Linguistic/ServiceManager/SpellCheckerList/fr-FR"]);
        Assert.DoesNotContain(Settings(true).Keys, k => k.Contains("SpellCheckerList", StringComparison.Ordinal));
    }

    [Fact]
    public void Every_installed_dictionary_is_found()
    {
        using TemporaryFolder folder = new();
        folder.Write("extensions/dict-fr/dictionaries.xcu", """
            <oor:component-data xmlns:oor="http://openoffice.org/2001/registry" oor:name="Linguistic" oor:package="org.openoffice.Office">
              <node oor:name="ServiceManager"><node oor:name="Dictionaries">
                <node oor:name="HunSpellDic_fr" oor:op="fuse">
                  <prop oor:name="Format" oor:type="xs:string"><value>DICT_SPELL</value></prop>
                  <prop oor:name="Locales" oor:type="oor:string-list"><value>fr-FR fr-BE
                    fr-SN</value></prop>
                </node>
                <node oor:name="HyphDic_it" oor:op="fuse">
                  <prop oor:name="Format" oor:type="xs:string"><value>DICT_HYPH</value></prop>
                  <prop oor:name="Locales" oor:type="oor:string-list"><value>it-IT</value></prop>
                </node>
              </node></node>
            </oor:component-data>
            """);
        Assert.Equal(["fr-BE", "fr-FR", "fr-SN"], InstalledDictionaries.FindSpellingLocales(folder.Path));
    }

    [Fact]
    public void An_active_spell_checker_is_detected()
    {
        string off = ProfileSettings.Build(new ProfileOptions { SpellChecker = false, SpellingLocales = ["fr-FR"], WorkFolder = "/x" });
        Assert.Empty(ProfileSettings.FindActiveSpellingLocales(off));
        string on = off.Replace("LastFoundSpellCheckers", "SpellCheckerList", StringComparison.Ordinal);
        Assert.Equal(["fr-FR"], ProfileSettings.FindActiveSpellingLocales(on));
    }

    [Theory]
    [InlineData(@"C:\Users\Examen\Mes copies", "file:///C:/Users/Examen/Mes%20copies")]
    [InlineData("/home/é/a#b", "file:///home/%C3%A9/a%23b")]
    public void Paths_become_urls(string path, string url) => Assert.Equal(url, ProfileSettings.ToFileUrl(path));

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Only_a_mode_with_the_voice_gets_its_buttons(bool readAloud)
    {
        using MemoryStream stream = new(PreauExtension.Build(readAloud));
        using ZipArchive archive = new(stream);
        string[] always = ["META-INF/manifest.xml", "Preau/Copies.xba", "Preau/Lecture.xba", "Preau/dialog.xlb", "Preau/script.xlb", "description.xml"];
        Assert.Equal(
            readAloud ? ["Addons.xcu", .. always[..5], "WriterWindowState.xcu", always[5]] : always,
            archive.Entries.Select(e => e.FullName).Order(StringComparer.Ordinal));
        using StreamReader manifest = new(archive.GetEntry("META-INF/manifest.xml")!.Open());
        Assert.Equal(readAloud, manifest.ReadToEnd().Contains(".xcu", StringComparison.Ordinal));
        Assert.Equal(PreauExtension.Build(readAloud), PreauExtension.Build(readAloud));
    }

    [Fact]
    public void The_save_argument_cannot_be_hijacked()
    {
        Assert.Equal(
            """macro:///Preau.Copies.SaveAll("file:///C:/t","file:///C:/Preau%20x","a1")""",
            PreauExtension.SaveAllArgument(@"C:\t", @"C:\Preau x", "a1"));
        Assert.Throws<ArgumentException>(() => PreauExtension.SaveAllArgument(@"C:\t", "C:\\a\"b", "a1"));
        Assert.Throws<ArgumentException>(() => PreauExtension.SaveAllArgument(@"C:\t", @"C:\a", "a\")"));
    }

    [Fact]
    public void An_unfinished_report_is_ignored()
    {
        Assert.Null(SaveReport.Parse(""));
        Assert.Null(SaveReport.Parse("OK a.odt\n"));
        SaveReport report = SaveReport.Parse("OK a.odt\r\nVIDE\r\nERREUR b.odt : disque plein\r\nFIN\r\n")!;
        Assert.Equal(1, report.Saved);
        Assert.Equal(["b.odt : disque plein"], report.Failures);
    }

    [Fact]
    public void The_calculator_of_an_extension_loses_its_button()
    {
        using TemporaryFolder folder = new();
        string extension = Path.Combine(folder.Path, "essai.oxt");
        using (ZipArchive archive = ZipFile.Open(extension, ZipArchiveMode.Create))
        {
            using StreamWriter writer = new(archive.CreateEntry("Addons-college.xcu").Open());
            writer.Write("""
                <oor:component-data xmlns:oor="http://openoffice.org/2001/registry" oor:name="Addons" oor:package="org.openoffice.Office">
                  <node oor:name="AddonUI"><node oor:name="OfficeToolBar"><node oor:name="Essai.Maths" oor:op="replace">
                    <node oor:name="b1" oor:op="replace"><prop oor:name="URL"><value>macro:///Essai.Fractions.Ouvrir</value></prop></node>
                    <node oor:name="b2" oor:op="replace"><prop oor:name="URL"><value>macro:///Essai.Calculatrice.Ouvrir</value></prop></node>
                  </node></node></node>
                </oor:component-data>
                """);
        }

        string button = Assert.Single(ExtensionButtons.Find(extension, ["macro:///Essai.Calculatrice."]));
        Assert.Equal("/org.openoffice.Office.Addons/AddonUI/OfficeToolBar/Essai.Maths/b2", button);
        Assert.Empty(ExtensionButtons.Find(extension, []));

        string settings = ProfileSettings.HideButtons(ProfileSettings.Build(new ProfileOptions { SpellChecker = true, WorkFolder = "/travail" }), [button]);
        XElement item = XDocument.Parse(settings).Root!.Elements("item").Last();
        Assert.Equal(button, (string)item.Attribute(Oor + "path")!);
        Assert.Equal("Context", (string)item.Element("prop")!.Attribute(Oor + "name")!);
    }

    [Theory]
    [InlineData("Copie.odt", true)]
    [InlineData("Exposé.odp", true)]
    [InlineData("Exposé du professeur.PPTX", true)]
    [InlineData("Sujet.pdf", false)]
    public void Work_done_with_LibreOffice_gets_a_pdf(string file, bool opens) => Assert.Equal(opens, OfficeSession.CanOpen(file));

    [Fact]
    public void Two_documents_with_the_same_name_keep_their_own_pdf()
    {
        WorkFile[] documents = [Written("Exercice.odt"), Written("exercice.ods"), Written("Ma copie.odt")];
        (string Path, string Relative)[] pdfs = [.. documents.Select(d => OfficeSession.PlacePdf(d, documents, "/pdf"))];
        Assert.Equal(["Exercice.odt.pdf", "exercice.ods.pdf", "Ma copie.pdf"], pdfs.Select(p => p.Relative));
        Assert.Equal(3, pdfs.Select(p => p.Path).Distinct(StringComparer.OrdinalIgnoreCase).Count());
        Assert.Equal(Path.Combine("/pdf", "Ma copie.pdf"), pdfs[2].Path); // Là où LibreOffice l'a déjà créé en enregistrant.

        static WorkFile Written(string name) => new("/bureau/" + name, name, default, 1);
    }

    [Theory]
    [InlineData("26.8.4", "25.8.7 26.2.7 26.8.3 26.8.4")]
    [InlineData("26.8.6", "26.8.6 27.2.0 27.2.1")]
    [InlineData("27.2.0", "27.2.0")]
    public void The_download_is_recent_but_settled(string expected, string listed)
    {
        string page = string.Concat(listed.Split(' ').Select(v => $"<a href=\"{v}/\">{v}/</a> <a href=\"/libreoffice/\">Parent</a>"));
        Version version = OfficeDownload.ChooseVersion(page);
        Assert.Equal(expected, version.ToString());
        Assert.EndsWith($"/stable/{expected}/win/x86_64/LibreOffice_{expected}_Win_x86-64.msi", OfficeDownload.InstallerOf(version, isArm: false).ToString(), StringComparison.Ordinal);
    }
}
