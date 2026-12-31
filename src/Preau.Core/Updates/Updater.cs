using System.Net;
using System.Security.Cryptography;
using System.Text.Json;
using Preau.Core.Locking;

namespace Preau.Core.Updates;

/// <summary>
/// Cherche une version plus récente du programme et de la liste des logiciels, sur GitHub seulement.
/// Rien n'est envoyé. Un fichier qui n'est pas signé par Préau n'est jamais gardé.
/// </summary>
public sealed class Updater(HttpClient http, PreauPaths paths, IReadOnlyList<string> trustedKeys, TimeProvider clock)
{
    private const string Releases = "https://github.com/JumperBoost/Preau/releases/";
    private const int MaximumText = 1024 * 1024;

    public static Uri ProgramSource { get; } = new(Releases + "latest/download/");

    /// <summary>La liste a sa propre publication : elle change quand Windows change, sans refaire le programme.</summary>
    public static Uri SoftwareSource { get; } = new(Releases + "download/logiciels/");

    /// <summary>La page de la dernière version, pour une personne.</summary>
    public static Uri LatestPage { get; } = new(Releases + "latest");

    /// <summary>Dit seulement si une version plus récente existe. Un échec ne gêne personne : il n'y a alors rien à dire.</summary>
    public async Task<Version?> FindNewerAsync(Version current)
    {
        try
        {
            byte[]? json = trustedKeys.Count == 0 ? null : await ReadSignedAsync(ProgramSource, "mise-a-jour.json", CancellationToken.None).ConfigureAwait(false);
            return json is not null && UpdateManifest.ReadIfNewer(json, current) is { } update ? Version.Parse(update.Version) : null;
        }
        catch (Exception e) when (IsExpected(e, CancellationToken.None))
        {
            return null;
        }
    }

    public async Task<UpdateStatus> RunAsync(Version current, CancellationToken stop)
    {
        DateTimeOffset now = clock.GetLocalNow();
        if (trustedKeys.Count == 0)
        {
            return new UpdateStatus { Checked = now, Problem = "Cette version d'essai ne se met pas à jour." };
        }

        string? problem = null;
        try
        {
            await UpdateSoftwareAsync(stop).ConfigureAwait(false);
        }
        catch (Exception e) when (IsExpected(e, stop))
        {
            problem = Describe(e);
        }

        try
        {
            return new UpdateStatus { Checked = now, Ready = await DownloadProgramAsync(current, stop).ConfigureAwait(false), Problem = problem };
        }
        catch (Exception e) when (IsExpected(e, stop))
        {
            return new UpdateStatus { Checked = now, Problem = Describe(e) };
        }
    }

    private async Task UpdateSoftwareAsync(CancellationToken stop)
    {
        if (await ReadSignedAsync(SoftwareSource, "logiciels.json", stop).ConfigureAwait(false) is not { } json)
        {
            return;
        }

        SoftwareList received = SoftwareList.Read(new MemoryStream(json));
        if (received.Version > SoftwareList.Load(paths.Software).Version)
        {
            string next = paths.Software + ".nouveau";
            await File.WriteAllBytesAsync(next, json, stop).ConfigureAwait(false);
            File.Move(next, paths.Software, overwrite: true);
        }
    }

    private async Task<string?> DownloadProgramAsync(Version current, CancellationToken stop)
    {
        byte[]? json = await ReadSignedAsync(ProgramSource, "mise-a-jour.json", stop).ConfigureAwait(false);
        UpdateManifest? update = json is null ? null : UpdateManifest.ReadIfNewer(json, current);
        if (update is null)
        {
            ForgetInstaller();
            return null;
        }

        if (!update.Matches(paths.UpdateInstaller))
        {
            using HttpResponseMessage response = await GetAsync(new Uri(ProgramSource, update.FileName), stop).ConfigureAwait(false);
            await using (Stream source = await response.Content.ReadAsStreamAsync(stop).ConfigureAwait(false))
            await using (FileStream target = File.Create(paths.UpdateInstaller))
            {
                await CopyAsync(source, target, update.Size, stop).ConfigureAwait(false);
            }

            if (!update.Matches(paths.UpdateInstaller))
            {
                File.Delete(paths.UpdateInstaller);
                throw new InvalidDataException("La nouvelle version est arrivée abîmée.");
            }
        }

        return update.Version;
    }

    /// <summary>Juste après une mise à jour, l'installeur tourne encore. La recherche du lendemain l'effacera.</summary>
    private void ForgetInstaller()
    {
        try
        {
            File.Delete(paths.UpdateInstaller);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
        }
    }

    /// <returns>Null si rien n'a encore été publié sous ce nom.</returns>
    private async Task<byte[]?> ReadSignedAsync(Uri source, string name, CancellationToken stop)
    {
        byte[] data;
        try
        {
            data = await ReadAsync(new Uri(source, name), stop).ConfigureAwait(false);
        }
        catch (HttpRequestException e) when (e.StatusCode == HttpStatusCode.NotFound)
        {
            return null;
        }

        byte[] signature = await ReadAsync(new Uri(source, name + ".sig"), stop).ConfigureAwait(false);
        return TrustedKeys.IsSigned(trustedKeys, data, signature)
            ? data
            : throw new CryptographicException("La mise à jour n'est pas signée par Préau. Elle est ignorée.");
    }

    private async Task<byte[]> ReadAsync(Uri address, CancellationToken stop)
    {
        using HttpResponseMessage response = await GetAsync(address, stop).ConfigureAwait(false);
        await using Stream source = await response.Content.ReadAsStreamAsync(stop).ConfigureAwait(false);
        using MemoryStream text = new();
        await CopyAsync(source, text, MaximumText, stop).ConfigureAwait(false);
        return text.ToArray();
    }

    private async Task<HttpResponseMessage> GetAsync(Uri address, CancellationToken stop)
    {
        HttpResponseMessage response = await http.GetAsync(address, HttpCompletionOption.ResponseHeadersRead, stop).ConfigureAwait(false);
        return response.EnsureSuccessStatusCode();
    }

    private static async Task CopyAsync(Stream source, Stream target, long maximum, CancellationToken stop)
    {
        byte[] buffer = new byte[128 * 1024];
        long done = 0;
        int read;
        while ((read = await source.ReadAsync(buffer, stop).ConfigureAwait(false)) > 0)
        {
            done += read;
            if (done > maximum)
            {
                throw new InvalidDataException("Le fichier reçu est plus gros que prévu.");
            }

            await target.WriteAsync(buffer.AsMemory(0, read), stop).ConfigureAwait(false);
        }
    }

    private static string Describe(Exception e) => e switch
    {
        HttpRequestException or OperationCanceledException => "GitHub n'a pas répondu. Préau réessaie bientôt.",
        IOException or UnauthorizedAccessException => $"Le téléchargement n'a pas abouti. Préau réessaie bientôt. ({e.Message})",
        _ => e.Message,
    };

    /// <summary>L'arrêt du service n'est pas un échec de mise à jour.</summary>
    private static bool IsExpected(Exception e, CancellationToken stop) =>
        !stop.IsCancellationRequested
        && e is HttpRequestException or OperationCanceledException or IOException or UnauthorizedAccessException
            or CryptographicException or InvalidDataException or JsonException;
}
