using System.Diagnostics;
using Preau.Core.Aids;
using Preau.Core.Copies;
using Preau.Core.LibreOffice;
using Preau.Core.Settings;
using Xunit.Abstractions;

namespace Preau.Core.Tests;

/// <summary>
/// Demande un vrai LibreOffice et un écran. PREAU_LIBREOFFICE donne son dossier « program ».
/// PREAU_AIDES, facultatif, donne un dossier d'extensions .oxt à essayer aussi.
/// </summary>
public sealed class LibreOfficeFactAttribute : FactAttribute
{
    public LibreOfficeFactAttribute()
    {
        if (Environment.GetEnvironmentVariable("PREAU_LIBREOFFICE") is null)
        {
            Skip = "PREAU_LIBREOFFICE n'est pas défini.";
        }
    }
}

public sealed class LibreOfficeEndToEndTests(ITestOutputHelper log) : IDisposable
{
    private const string Dictation = """
        <?xml version="1.0" encoding="UTF-8"?>
        <office:document xmlns:office="urn:oasis:names:tc:opendocument:xmlns:office:1.0" xmlns:text="urn:oasis:names:tc:opendocument:xmlns:text:1.0" office:version="1.3" office:mimetype="application/vnd.oasis.opendocument.text"><office:body><office:text><text:p>Les enfants jouait.</text:p></office:text></office:body></office:document>
        """;

    private readonly TemporaryFolder _folder = new();

    public void Dispose()
    {
        foreach (Process process in Process.GetProcessesByName("soffice.bin"))
        {
            process.Kill();
            process.WaitForExit(5000);
        }

        _folder.Dispose();
    }

    /// <summary>Le même chemin que pendant un contrôle : modèle préparé, copié dans le compte, feuille ouverte, « Terminer ».</summary>
    [LibreOfficeFact]
    public void A_copied_profile_opens_the_sheet_and_saves_it_with_its_pdf()
    {
        OfficeInstallation office = new(Environment.GetEnvironmentVariable("PREAU_LIBREOFFICE")!);
        string desktop = _folder.Sub("Bureau");
        string aids = Environment.GetEnvironmentVariable("PREAU_AIDES") ?? _folder.Sub("aides");
        ProfileBuilder builder = new(office, _folder.Sub("modeles"), aids, desktop);
        ExamMode mode = new PreauSettings().Modes[^1];
        Measure("modèle préparé", () => Assert.True(builder.Build(mode, AidCatalog.LoadBuiltin())));
        Assert.False(builder.Build(mode, AidCatalog.LoadBuiltin()));

        OfficeSession session = new(office, Path.Combine(_folder.Path, "compte", "LibreOffice", "4"), desktop, Path.Combine(_folder.Path, "sortie à lire"));
        string leftOver = _folder.Write("Bureau/.~lock.Ma dictée.fodt#", ",UN-AUTRE-PC/Examen,PC,05.01.2027 10:42,file:///C:/Users/Examen/LibreOffice/4;");
        Measure("modèle copié", () => session.UseProfile(builder.FolderOf(mode)));
        Assert.False(File.Exists(leftOver)); // Après une coupure de courant, la feuille s'ouvrirait en lecture seule.
        DateTimeOffset start = DateTimeOffset.Now;
        string sheet = _folder.Write("Bureau/Ma dictée.fodt", Dictation);
        Measure("feuille ouverte", () => session.Open(sheet, TimeSpan.FromSeconds(40)));

        WorkFolder work = new(desktop, _folder.Write("vierge.odt", "feuille vierge"));
        Measure("enregistré", () => Assert.True(session.SaveChanged(TimeSpan.FromSeconds(30))));
        OfficeOutput done = new([], false);
        Measure("terminé", () => done = session.SaveAll(() => work.ListEditedSince(start.AddSeconds(-5)), TimeSpan.FromSeconds(30)));
        Assert.True(done.IsComplete);
        string pdf = Assert.Single(done.Pdfs).FullPath;
        Assert.Equal("%PDF"u8.ToArray(), File.ReadAllBytes(pdf)[..4]);

        // Le compte rendu prouve que c'est LibreOffice déjà ouvert qui a enregistré, pas la conversion de secours.
        string report = File.ReadAllText(Assert.Single(Directory.EnumerateFiles(Path.GetDirectoryName(pdf)!, "enregistrement*.txt")));
        SaveReport saved = SaveReport.Parse(report)!;
        Assert.Empty(saved.Failures);
        Assert.Equal(1, saved.Saved);
    }

    private void Measure(string what, Action action)
    {
        long start = Environment.TickCount64;
        action();
        log.WriteLine($"{what} : {(Environment.TickCount64 - start) / 1000.0:0.0} s");
    }
}
