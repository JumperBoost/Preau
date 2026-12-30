using System.Diagnostics;
using Preau.Core.Copies;

namespace Preau.Core.LibreOffice;

/// <summary>Le LibreOffice de l'élève pendant un contrôle.</summary>
/// <param name="profile">Le profil par défaut du compte : un double-clic sur un fichier utilise alors le même mode.</param>
/// <param name="desktop">Où l'élève travaille.</param>
/// <param name="output">Où écrire les PDF et le compte rendu d'enregistrement.</param>
public sealed class OfficeSession(OfficeInstallation office, string profile, string desktop, string output)
{
    private static readonly string[] Extensions = [".odt", ".ods", ".odg", ".odp", ".doc", ".docx", ".fodt", ".rtf", ".xls", ".xlsx"];

    private string ProfileArgument => "-env:UserInstallation=" + ProfileSettings.ToFileUrl(profile);

    public static bool CanOpen(string file) => Extensions.Contains(Path.GetExtension(file), StringComparer.OrdinalIgnoreCase);

    /// <summary>Met en place le profil d'un mode, préparé par le service.</summary>
    public void UseProfile(string template)
    {
        CloseAll();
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
        Start(ProfileArgument, "--norestore", "--nologo", document);

        // LibreOffice pose un verrou à côté du document quand il l'a ouvert.
        string expected = Path.Combine(Path.GetDirectoryName(document)!, $".~lock.{Path.GetFileName(document)}#");
        WaitFor(() => File.Exists(expected), timeout);
    }

    /// <summary>Fait enregistrer tout ce qui est ouvert, et crée un PDF par document.</summary>
    /// <param name="listWork">Relit les fichiers écrits pendant le contrôle.</param>
    public IReadOnlyList<WorkFile> SaveAll(Func<IReadOnlyList<WorkFile>> listWork, TimeSpan timeout)
    {
        if (Directory.Exists(output))
        {
            Directory.Delete(output, recursive: true);
        }

        Directory.CreateDirectory(output);
        if (IsRunning())
        {
            string token = $"enregistrement{Environment.TickCount64}";
            Start(ProfileArgument, PreauExtension.SaveAllArgument(desktop, output, token));
            WaitFor(() => File.Exists(Path.Combine(output, token + ".txt")), timeout);
        }

        return CreatePdfs(listWork(), timeout);
    }

    /// <summary>Un PDF par document. Ceux que l'enregistrement a déjà faits sont gardés.</summary>
    public IReadOnlyList<WorkFile> CreatePdfs(IReadOnlyList<WorkFile> files, TimeSpan timeout)
    {
        List<WorkFile> pdfs = [];
        foreach (WorkFile file in files.Where(f => CanOpen(f.FullPath)))
        {
            string pdf = Path.Combine(output, Path.GetFileNameWithoutExtension(file.FullPath) + ".pdf");
            if (!File.Exists(pdf))
            {
                using Process? process = Start(ProfileArgument, "--headless", "--convert-to", "pdf", "--outdir", output, file.FullPath);
                process?.WaitForExit(timeout);
            }

            if (File.Exists(pdf))
            {
                FileInfo info = new(pdf);
                pdfs.Add(new WorkFile(pdf, Path.ChangeExtension(file.RelativePath, ".pdf"), info.LastWriteTimeUtc, info.Length));
            }
        }

        return pdfs;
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
