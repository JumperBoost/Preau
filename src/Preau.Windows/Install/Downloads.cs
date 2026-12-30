using System.Diagnostics;
using System.Runtime.InteropServices;
using Preau.Core.LibreOffice;

namespace Preau.Windows.Install;

/// <summary>Télécharge et installe ce que l'administrateur demande. Rien n'est envoyé, hormis la demande du fichier.</summary>
public sealed class Downloads : IDisposable
{
    private const string OfficeSigner = "The Document Foundation";

    private readonly HttpClient _http = new() { Timeout = TimeSpan.FromMinutes(20) };

    public Downloads() => _http.DefaultRequestHeaders.UserAgent.ParseAdd("Preau");

    public async Task SaveAsync(Uri address, string path, IProgress<double>? progress = null)
    {
        using HttpResponseMessage response = await _http.GetAsync(address, HttpCompletionOption.ResponseHeadersRead).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();
        long? total = response.Content.Headers.ContentLength;
        using Stream source = await response.Content.ReadAsStreamAsync().ConfigureAwait(false);
        using FileStream target = File.Create(path);
        byte[] buffer = new byte[128 * 1024];
        long done = 0;
        int read;
        while ((read = await source.ReadAsync(buffer).ConfigureAwait(false)) > 0)
        {
            await target.WriteAsync(buffer.AsMemory(0, read)).ConfigureAwait(false);
            done += read;
            if (total > 0)
            {
                progress?.Report((double)done / total.Value);
            }
        }

        if (total is { } expected && done != expected)
        {
            throw new IOException("Le téléchargement s'est arrêté avant la fin.");
        }
    }

    /// <summary>Télécharge LibreOffice, vérifie qui l'a signé, puis l'installe sans rien demander.</summary>
    /// <param name="folder">Un dossier où seul un administrateur peut écrire : le fichier va être lancé.</param>
    /// <param name="progress">De 0 à 1 pendant le téléchargement ; 1 pendant l'installation.</param>
    public async Task InstallOfficeAsync(string folder, IProgress<double> progress)
    {
        string index = await _http.GetStringAsync(OfficeDownload.Index).ConfigureAwait(false);
        bool isArm = RuntimeInformation.OSArchitecture == Architecture.Arm64;
        string file = Path.Combine(folder, "LibreOffice.msi");
        try
        {
            await SaveAsync(OfficeDownload.InstallerOf(OfficeDownload.ChooseVersion(index), isArm), file, progress).ConfigureAwait(false);
            if (!FileSignature.IsSignedBy(file, OfficeSigner))
            {
                throw new InvalidDataException("Le fichier reçu n'est pas signé par la Document Foundation.");
            }

            string installer = Path.Combine(Environment.SystemDirectory, "msiexec.exe");
            using Process process = Process.Start(new ProcessStartInfo(installer)
            {
                ArgumentList = { "/i", file, "/qn", "/norestart", "CREATEDESKTOPLINK=0", "QUICKSTART=0", "REGISTER_ALL_MSO_TYPES=0" },
                UseShellExecute = false,
            })!;
            await process.WaitForExitAsync().ConfigureAwait(false);

            // 3010 : installé, un redémarrage est conseillé.
            if (process.ExitCode is not (0 or 3010))
            {
                throw new InvalidOperationException($"L'installation de LibreOffice s'est arrêtée (code {process.ExitCode}).");
            }
        }
        finally
        {
            File.Delete(file);
        }
    }

    public void Dispose() => _http.Dispose();
}
