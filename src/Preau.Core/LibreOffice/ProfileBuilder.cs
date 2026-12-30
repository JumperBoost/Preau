using System.Diagnostics;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Preau.Core.Aids;
using Preau.Core.Settings;
using Preau.Core.Storage;

namespace Preau.Core.LibreOffice;

/// <summary>
/// Prépare à l'avance un profil LibreOffice par mode, extensions comprises. Au début du contrôle,
/// il ne reste qu'à le copier : l'élève n'attend pas l'installation des extensions.
/// </summary>
public sealed class ProfileBuilder(OfficeInstallation office, string profilesFolder, string extensionsFolder, string workFolder)
{
    private const string StampName = "preau.txt";

    /// <summary>Extension fournie par l'administrateur pour cette aide, ou null si elle manque.</summary>
    public static string? FindExtension(string extensionsFolder, Aid aid)
    {
        if (!Directory.Exists(extensionsFolder))
        {
            return null;
        }

        return Directory.EnumerateFiles(extensionsFolder, "*.oxt", new EnumerationOptions { MatchCasing = MatchCasing.CaseInsensitive })
            .Where(f => aid.ExtensionNames.Any(n => Path.GetFileName(f).StartsWith(n, StringComparison.OrdinalIgnoreCase)))
            .Order(StringComparer.OrdinalIgnoreCase)
            .LastOrDefault();
    }

    public string FolderOf(ExamMode mode) => Path.Combine(profilesFolder, mode.Id);

    /// <summary>Refait le profil si le mode, LibreOffice ou une extension a changé.</summary>
    /// <returns>Vrai si le profil a été refait.</returns>
    public bool Build(ExamMode mode, AidCatalog catalog)
    {
        (Aid Aid, string File)[] found =
        [
            .. mode.Aids.Select(catalog.Find).OfType<Aid>().Where(a => a.Kind == AidKind.LibreOfficeExtension)
                .Select(a => (a, FindExtension(extensionsFolder, a)!)).Where(e => e.Item2 is not null),
        ];
        string[] extensions = [.. found.Select(e => e.File)];
        string[] hidden = mode.Allows(AidIds.Calculator)
            ? []
            : [.. found.SelectMany(e => ExtensionButtons.Find(e.File, e.Aid.CalculatorCommands))];
        bool spelling = mode.Allows(AidIds.SpellChecker);
        string settings = ProfileSettings.Build(new ProfileOptions
        {
            SpellChecker = spelling,
            SpellingLocales = spelling ? [] : InstalledDictionaries.FindSpellingLocales(office.ShareFolder),
            WorkFolder = workFolder,
        });
        string target = FolderOf(mode);
        string stamp = ComputeStamp(settings + string.Join('\n', hidden), extensions);
        string stampFile = Path.Combine(target, StampName);
        if (File.Exists(stampFile) && File.ReadAllText(stampFile) == stamp)
        {
            return false;
        }

        // Préparé à côté puis échangé : un contrôle qui commence pendant ce temps garde l'ancien profil.
        string building = target + ".nouveau";
        DeleteFolder(building);
        Directory.CreateDirectory(Path.Combine(building, "user"));
        string settingsFile = Path.Combine(building, "user", ProfileSettings.FileName);
        File.WriteAllText(settingsFile, settings);
        string own = Path.Combine(building, PreauExtension.FileName);
        using (FileStream stream = File.Create(own))
        {
            PreauExtension.Write(stream);
        }

        foreach (string extension in extensions.Prepend(own))
        {
            Install(building, extension);
        }

        if (hidden.Length > 0)
        {
            File.WriteAllText(settingsFile, ProfileSettings.HideButtons(File.ReadAllText(settingsFile), hidden));
        }

        File.Delete(own);
        AtomicFile.WriteAllText(Path.Combine(building, StampName), stamp);
        DeleteFolder(target);
        Directory.Move(building, target);
        return true;
    }

    private void Install(string profile, string extension)
    {
        ProcessStartInfo start = new(
            office.Unopkg,
            ["add", "--suppress-license", "--force", "-env:UserInstallation=" + ProfileSettings.ToFileUrl(profile), extension])
        {
            CreateNoWindow = true,
            UseShellExecute = false,
            RedirectStandardError = true,
            RedirectStandardOutput = true,
        };
        using Process process = Process.Start(start)!;
        Task<string> error = process.StandardError.ReadToEndAsync();
        _ = process.StandardOutput.ReadToEndAsync();
        if (!process.WaitForExit(TimeSpan.FromMinutes(3)))
        {
            process.Kill(entireProcessTree: true);
            throw new TimeoutException($"LibreOffice n'a pas fini d'installer {Path.GetFileName(extension)}.");
        }

        if (process.ExitCode != 0)
        {
            throw new InvalidOperationException($"LibreOffice a refusé {Path.GetFileName(extension)} : {error.Result.Trim()}");
        }
    }

    private string ComputeStamp(string settings, string[] extensions)
    {
        StringBuilder text = new(settings);
        text.AppendLine(typeof(ProfileBuilder).Assembly.GetName().Version?.ToString());
        foreach (string file in extensions.Append(office.Soffice))
        {
            FileInfo info = new(file);
            text.AppendLine(CultureInfo.InvariantCulture, $"{info.Name}|{info.Length}|{info.LastWriteTimeUtc.Ticks}");
        }

        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text.ToString())));
    }

    private static void DeleteFolder(string folder)
    {
        if (Directory.Exists(folder))
        {
            Directory.Delete(folder, recursive: true);
        }
    }
}
