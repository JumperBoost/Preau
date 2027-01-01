using System.Diagnostics;
using System.Globalization;
using Preau.Core.Copies;

namespace Preau.Core.LibreOffice;

/// <summary>Ce que LibreOffice a fait à la demande de Préau.</summary>
/// <param name="IsComplete">Faux si un document ouvert n'est peut-être pas enregistré.</param>
public sealed record OfficeOutput(IReadOnlyList<WorkFile> Pdfs, bool IsComplete);

/// <summary>Le LibreOffice de l'élève pendant un contrôle.</summary>
/// <param name="profile">Le profil par défaut du compte : un double-clic sur un fichier utilise alors le même mode.</param>
/// <param name="desktop">Où l'élève travaille.</param>
/// <param name="output">Où écrire les PDF et le compte rendu d'enregistrement.</param>
public sealed class OfficeSession(OfficeInstallation office, string profile, string desktop, string output)
{
    private const string ReportPrefix = "enregistrement";

    private readonly Lock _saving = new();

    private static readonly string[] Extensions = [".odt", ".ods", ".odg", ".odp", ".doc", ".docx", ".fodt", ".rtf", ".xls", ".xlsx", ".ppt", ".pptx"];

    private string ProfileArgument => "-env:UserInstallation=" + ProfileSettings.ToFileUrl(profile);

    public static bool CanOpen(string file) => Extensions.Contains(Path.GetExtension(file), StringComparer.OrdinalIgnoreCase);

    /// <summary>Met en place le profil d'un mode, préparé par le service.</summary>
    public void UseProfile(string template)
    {
        CloseAll();
        ClearOutput();
        ClearLocks();
        if (Directory.Exists(profile))
        {
            Directory.Delete(profile, recursive: true);
        }

        if (!Directory.Exists(template))
        {
            return; // Sans modèle, LibreOffice s'ouvre avec ses réglages d'origine. Le contrôle peut se faire.
        }

        foreach (string folder in Directory.EnumerateDirectories(template, "*", SearchOption.AllDirectories))
        {
            Directory.CreateDirectory(Path.Combine(profile, Path.GetRelativePath(template, folder)));
        }

        foreach (string file in Directory.EnumerateFiles(template, "*", SearchOption.AllDirectories))
        {
            File.Copy(file, Path.Combine(profile, Path.GetRelativePath(template, file)));
        }
    }

    /// <summary>Ouvre un document et attend qu'il soit à l'écran.</summary>
    public void Open(string document, TimeSpan timeout)
    {
        // Surtout pas « --norestore » : LibreOffice couperait aussi son enregistrement automatique.
        Start(ProfileArgument, "--nologo", document);

        // LibreOffice pose un verrou à côté du document quand il l'a ouvert.
        string expected = Path.Combine(Path.GetDirectoryName(document)!, $".~lock.{Path.GetFileName(document)}#");
        WaitFor(() => File.Exists(expected), timeout);
    }

    /// <summary>Fait enregistrer tout ce qui est ouvert, et crée un PDF par document.</summary>
    /// <param name="listWork">Relit les fichiers écrits pendant le contrôle.</param>
    public OfficeOutput SaveAll(Func<IReadOnlyList<WorkFile>> listWork, TimeSpan timeout)
    {
        lock (_saving)
        {
            ClearOutput();
            bool isComplete = !IsRunning() || Ask(PreauExtension.SaveAllArgument, timeout);
            return new OfficeOutput(CreatePdfs(listWork(), timeout), isComplete);
        }
    }

    /// <summary>Fait enregistrer ce qui a changé, sans gêner l'élève qui écrit.</summary>
    /// <returns>Vrai si tout ce qui est à l'écran est maintenant sur le disque.</returns>
    public bool SaveChanged(TimeSpan timeout)
    {
        lock (_saving)
        {
            if (!IsRunning())
            {
                return true; // LibreOffice est fermé : rien n'attend d'être enregistré.
            }

            Directory.CreateDirectory(output);
            foreach (string report in Directory.EnumerateFiles(output, ReportPrefix + "*"))
            {
                File.Delete(report);
            }

            return Ask(PreauExtension.SaveChangedArgument, timeout);
        }
    }

    /// <summary>Un PDF par document. Ceux que l'enregistrement a déjà faits sont gardés.</summary>
    public IReadOnlyList<WorkFile> CreatePdfs(IReadOnlyList<WorkFile> files, TimeSpan timeout)
    {
        List<WorkFile> pdfs = [];
        WorkFile[] documents = [.. files.Where(f => CanOpen(f.FullPath))];
        foreach (WorkFile file in documents)
        {
            (string pdf, string relative) = PlacePdf(file, documents, output);
            if (!File.Exists(pdf))
            {
                using Process? process = Start(ProfileArgument, "--headless", "--convert-to", "pdf", "--outdir", Path.GetDirectoryName(pdf)!, file.FullPath);
                process?.WaitForExit(timeout);
            }

            if (File.Exists(pdf))
            {
                FileInfo info = new(pdf);
                pdfs.Add(new WorkFile(pdf, relative, info.LastWriteTimeUtc, info.Length));
            }
        }

        return pdfs;
    }

    /// <summary>LibreOffice donnerait le même PDF à « Exercice.odt » et « Exercice.ods » : chacun a alors son dossier, et son nom complet.</summary>
    /// <returns>Où le PDF est créé, et son nom à côté de la copie.</returns>
    internal static (string Path, string Relative) PlacePdf(WorkFile file, WorkFile[] documents, string output)
    {
        string name = Path.GetFileNameWithoutExtension(file.FullPath);
        return documents.Count(d => name.Equals(Path.GetFileNameWithoutExtension(d.FullPath), StringComparison.OrdinalIgnoreCase)) == 1
            ? (Path.Combine(output, name + ".pdf"), Path.ChangeExtension(file.RelativePath, ".pdf"))
            : (Path.Combine(output, Array.IndexOf(documents, file).ToString(CultureInfo.InvariantCulture), name + ".pdf"), file.RelativePath + ".pdf");
    }

    /// <summary>Passe une demande au LibreOffice ouvert et attend son compte rendu.</summary>
    /// <returns>Vrai si LibreOffice a répondu à temps, et tout enregistré.</returns>
    private bool Ask(Func<string, string, string, string> request, TimeSpan timeout)
    {
        string token = $"{ReportPrefix}{Environment.TickCount64}";
        string report = Path.Combine(output, token + ".txt");
        Start(ProfileArgument, request(desktop, output, token))?.Dispose();
        WaitFor(() => File.Exists(report), timeout);
        return File.Exists(report) && SaveReport.Parse(File.ReadAllText(report)) is { Succeeded: true };
    }

    /// <summary>Les PDF d'un contrôle ne restent pas pendant le suivant.</summary>
    private void ClearOutput()
    {
        if (Directory.Exists(output))
        {
            Directory.Delete(output, recursive: true);
        }

        Directory.CreateDirectory(output);
    }

    /// <summary>
    /// Après une coupure de courant, le verrou de LibreOffice reste à côté de la feuille : elle s'ouvrirait en lecture seule.
    /// </summary>
    private void ClearLocks()
    {
        if (!Directory.Exists(desktop))
        {
            return;
        }

        foreach (string file in Directory.EnumerateFiles(desktop, ".~lock.*#", SearchOption.AllDirectories))
        {
            try
            {
                File.Delete(file);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                // Au pire, LibreOffice propose d'ouvrir une copie. Le contrôle peut se faire.
            }
        }
    }

    private static bool IsRunning() => Running().Length > 0;

    /// <summary>Seulement dans cette session : un autre compte peut avoir LibreOffice ouvert.</summary>
    private static Process[] Running()
    {
        int session = Process.GetCurrentProcess().SessionId;
        return [.. Process.GetProcessesByName("soffice.bin").Where(p => p.SessionId == session)];
    }

    private static void CloseAll()
    {
        foreach (Process process in Running())
        {
            process.Kill(entireProcessTree: true);
            process.WaitForExit(5000);
        }
    }

    private Process? Start(params string[] arguments) =>
        Process.Start(new ProcessStartInfo(office.Soffice, arguments) { UseShellExecute = false });

    private static void WaitFor(Func<bool> condition, TimeSpan timeout)
    {
        long limit = Environment.TickCount64 + (long)timeout.TotalMilliseconds;
        while (!condition() && Environment.TickCount64 < limit)
        {
            Thread.Sleep(200);
        }
    }
}
