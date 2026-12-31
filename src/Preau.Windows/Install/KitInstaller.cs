using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using Preau.Core;
using Preau.Core.Aids;
using Preau.Core.LibreOffice;
using Preau.Core.Link;

namespace Preau.Windows.Install;

/// <summary>
/// Télécharge et installe ce que l'administrateur demande, une chose à la fois, depuis le site de chaque éditeur.
/// Le service s'en charge : fermer Gestion n'interrompt rien, et l'installation de LibreOffice ne peut pas fermer Gestion.
/// </summary>
/// <param name="onInstalled">Appelé après chaque réussite.</param>
public sealed class KitInstaller(PreauPaths paths, Func<AidCatalog> catalog, Action onInstalled, Action<string> log, CancellationToken stop) : IDisposable
{
    private const string OfficeSigner = "The Document Foundation";
    private const int RestartNeeded = 3010;
    private const int Attempts = 3;

    private static readonly TimeSpan BeforeRetry = TimeSpan.FromSeconds(5);

    private readonly Lock _lock = new();
    private readonly SemaphoreSlim _turn = new(1);
    private readonly Dictionary<string, InstallState> _states = [];

    public IReadOnlyList<InstallState> States
    {
        get
        {
            lock (_lock)
            {
                return [.. _states.Values];
            }
        }
    }

    public bool IsBusy => States.Any(s => s.IsRunning);

    /// <summary>Revient tout de suite. L'avancement est dans <see cref="States"/>.</summary>
    /// <returns>Faux si cette aide ne se télécharge pas.</returns>
    public bool Start(string id)
    {
        if (id != InstallState.Office && catalog().Find(id)?.Download is null)
        {
            return false;
        }

        lock (_lock)
        {
            if (_states.TryGetValue(id, out InstallState? known) && known.IsRunning)
            {
                return true;
            }

            _states[id] = new InstallState(id, InstallStep.Waiting);
        }

        _ = Task.Run(() => RunAsync(id), CancellationToken.None);
        return true;
    }

    public void Dispose() => _turn.Dispose();

    private async Task RunAsync(string id)
    {
        try
        {
            await _turn.WaitAsync(stop).ConfigureAwait(false);
            try
            {
                using HttpClient http = new() { Timeout = TimeSpan.FromMinutes(20) };
                http.DefaultRequestHeaders.UserAgent.ParseAdd("Preau");
                for (int attempt = 1; ; attempt++)
                {
                    try
                    {
                        await (id == InstallState.Office ? InstallOfficeAsync(http) : InstallExtensionAsync(http, catalog().Find(id)!)).ConfigureAwait(false);
                        break;
                    }
                    catch (Exception e) when (e is HttpRequestException or HttpIOException && attempt < Attempts)
                    {
                        log($"Installation de {id}, essai {attempt} : {e.Message}"); // Une coupure d'un instant ne doit pas demander un clic.
                        await Task.Delay(BeforeRetry, stop).ConfigureAwait(false);
                    }
                }
            }
            finally
            {
                _turn.Release();
            }

            lock (_lock)
            {
                _states.Remove(id);
            }

            log($"{id} est installé.");
            onInstalled();
        }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            log($"Installation de {id} : {e.Message}");
            Note(new InstallState(id, InstallStep.Failed, Problem: e is HttpRequestException or OperationCanceledException
                ? "Le téléchargement n'a pas abouti. Vérifier Internet, puis recommencer."
                : e.Message));
        }
    }

    private async Task InstallExtensionAsync(HttpClient http, Aid aid)
    {
        string file = Path.Combine(paths.Internal, aid.Id + ".tmp");
        try
        {
            await DownloadAsync(http, aid.Download!.Address, file, aid.Id).ConfigureAwait(false);
            using (FileStream stream = File.OpenRead(file))
            {
                string hash = Convert.ToHexString(await SHA256.HashDataAsync(stream, stop).ConfigureAwait(false));
                if (!hash.Equals(aid.Download.Sha256, StringComparison.OrdinalIgnoreCase))
                {
                    throw new InvalidDataException("Le fichier reçu n'est pas celui attendu. Il n'a pas été installé.");
                }
            }

            ExtensionFile.Put(paths, aid, file);
        }
        finally
        {
            File.Delete(file);
        }
    }

    private async Task InstallOfficeAsync(HttpClient http)
    {
        Note(new InstallState(InstallState.Office, InstallStep.Downloading));
        string index = await http.GetStringAsync(OfficeDownload.Index, stop).ConfigureAwait(false);
        Version version = OfficeDownload.ChooseVersion(index);
        string file = Path.Combine(paths.Internal, "LibreOffice.msi"); // Seul un administrateur peut écrire dans ce dossier.
        try
        {
            bool isArm = RuntimeInformation.OSArchitecture == Architecture.Arm64;
            await DownloadAsync(http, OfficeDownload.InstallerOf(version, isArm), file, InstallState.Office).ConfigureAwait(false);
            if (!FileSignature.IsSignedBy(file, OfficeSigner))
            {
                throw new InvalidDataException("Le fichier reçu n'est pas signé par la Document Foundation.");
            }

            Note(new InstallState(InstallState.Office, InstallStep.Installing));
            using Process process = Process.Start(new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "msiexec.exe"))
            {
                // Le service parle anglais, la langue est donc dite. Sans la dernière option, Windows fermerait les logiciels ouverts, dont Préau.
                ArgumentList =
                {
                    "/i", file, "/qn", "/norestart", "ALLUSERS=1", "UI_LANGS=fr", "CREATEDESKTOPLINK=1", "QUICKSTART=0",
                    "REGISTER_ALL_MSO_TYPES=0", "MSIRESTARTMANAGERCONTROL=Disable",
                },
                UseShellExecute = false,
            })!;
            await process.WaitForExitAsync(stop).ConfigureAwait(false);
            if (process.ExitCode is not (0 or RestartNeeded))
            {
                throw new InvalidOperationException($"L'installation de LibreOffice s'est arrêtée (code {process.ExitCode}).");
            }
        }
        finally
        {
            File.Delete(file);
        }
    }

    private async Task DownloadAsync(HttpClient http, Uri address, string path, string id)
    {
        Note(new InstallState(id, InstallStep.Downloading));
        using HttpResponseMessage response = await http.GetAsync(address, HttpCompletionOption.ResponseHeadersRead, stop).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();
        long? total = response.Content.Headers.ContentLength;
        using Stream source = await response.Content.ReadAsStreamAsync(stop).ConfigureAwait(false);
        using FileStream target = File.Create(path);
        byte[] buffer = new byte[128 * 1024];
        long done = 0;
        int read;
        while ((read = await source.ReadAsync(buffer, stop).ConfigureAwait(false)) > 0)
        {
            await target.WriteAsync(buffer.AsMemory(0, read), stop).ConfigureAwait(false);
            done += read;
            if (total > 0)
            {
                Note(new InstallState(id, InstallStep.Downloading, (double)done / total.Value));
            }
        }

        if (total is { } expected && done != expected)
        {
            throw new IOException("Le téléchargement s'est arrêté avant la fin.");
        }
    }

    private void Note(InstallState state)
    {
        lock (_lock)
        {
            _states[state.Id] = state;
        }
    }
}
