using System.Diagnostics;
using Preau.Core.LibreOffice;

namespace Preau.Core.Tests;

/// <summary>Demande un vrai LibreOffice et un écran. PREAU_SOFFICE donne le chemin de soffice.</summary>
public sealed class LibreOfficeFactAttribute : FactAttribute
{
    public LibreOfficeFactAttribute()
    {
        if (Environment.GetEnvironmentVariable("PREAU_SOFFICE") is null)
        {
            Skip = "PREAU_SOFFICE n'est pas défini.";
        }
    }
}

public sealed class LibreOfficeEndToEndTests : IDisposable
{
    private readonly string _soffice = Environment.GetEnvironmentVariable("PREAU_SOFFICE") ?? "";
    private readonly TemporaryFolder _folder = new();

    public void Dispose() => _folder.Dispose();

    private string Profile => "-env:UserInstallation=" + ProfileSettings.ToFileUrl(Path.Combine(_folder.Path, "profil"));

    [LibreOfficeFact]
    public async Task Everything_open_is_saved_with_its_pdf()
    {
        string work = _folder.Sub("Mes copies");
        string output = _folder.Sub("sortie à lire");
        string settings = ProfileSettings.Build(new ProfileOptions { SpellChecker = false, WorkFolder = work });
        _folder.Write(Path.Combine("profil", "user", ProfileSettings.FileName), settings);
        string extension = Path.Combine(_folder.Path, PreauExtension.FileName);
        using (FileStream stream = File.Create(extension))
        {
            PreauExtension.Write(stream);
        }

        string unopkg = Path.Combine(Path.GetDirectoryName(_soffice)!, OperatingSystem.IsWindows() ? "unopkg.com" : "unopkg");
        Assert.Equal(0, await RunAsync(unopkg, "add", "--suppress-license", "--force", Profile, extension));

        // Un document texte simple suffit : LibreOffice l'enregistre comme une copie.
        string sheet = Path.Combine(work, "Ma dictée.fodt");
        await File.WriteAllTextAsync(sheet, """
            <?xml version="1.0" encoding="UTF-8"?>
            <office:document xmlns:office="urn:oasis:names:tc:opendocument:xmlns:office:1.0" xmlns:text="urn:oasis:names:tc:opendocument:xmlns:text:1.0" office:version="1.3" office:mimetype="application/vnd.oasis.opendocument.text"><office:body><office:text><text:p>Les enfants jouait.</text:p></office:text></office:body></office:document>
            """);
        using Process office = Start(_soffice, Profile, "--norestore", "--writer", sheet);
        try
        {
            // Appeler l'extension avant l'ouverture du document démarrerait un second LibreOffice.
            await WaitForAsync(() => Directory.EnumerateFiles(work, ".~lock.*").Any());
            await RunAsync(_soffice, Profile, PreauExtension.SaveAllArgument(work, output, "essai1"));
            string report = Path.Combine(output, "essai1.txt");
            await WaitForAsync(() => File.Exists(report));

            SaveReport? result = SaveReport.Parse(await File.ReadAllTextAsync(report));
            Assert.NotNull(result);
            Assert.Empty(result.Failures);
            Assert.Equal(1, result.Saved);
            byte[] pdf = await File.ReadAllBytesAsync(Path.Combine(output, "Ma dictée.pdf"));
            Assert.Equal("%PDF"u8.ToArray(), pdf[..4]);
        }
        finally
        {
            foreach (Process process in Process.GetProcessesByName("soffice.bin"))
            {
                process.Kill();
            }
        }
    }

    private static async Task WaitForAsync(Func<bool> condition)
    {
        for (int i = 0; i < 100 && !condition(); i++)
        {
            await Task.Delay(TimeSpan.FromMilliseconds(200));
        }

        Assert.True(condition());
    }

    private static Process Start(string program, params string[] arguments) => Process.Start(new ProcessStartInfo(program, arguments))!;

    private static async Task<int> RunAsync(string program, params string[] arguments)
    {
        using Process process = Start(program, arguments);
        using CancellationTokenSource timeout = new(TimeSpan.FromSeconds(40));
        await process.WaitForExitAsync(timeout.Token);
        return process.ExitCode;
    }
}
