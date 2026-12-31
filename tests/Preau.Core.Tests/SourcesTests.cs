using System.Security.Cryptography;
using Preau.Core.Aids;
using Preau.Core.LibreOffice;

namespace Preau.Core.Tests;

/// <summary>Les adresses où Préau télécharge répondent-elles encore, avec les fichiers attendus ? Lancé chaque semaine par la veille.</summary>
public sealed class SourcesTests : IDisposable
{
    private readonly HttpClient _http = new() { Timeout = TimeSpan.FromMinutes(5) };

    public SourcesTests() => _http.DefaultRequestHeaders.UserAgent.ParseAdd("Preau");

    public static TheoryData<string> Downloads => [.. AidCatalog.LoadBuiltin().All.Where(a => a.Download is not null).Select(a => a.Id)];

    public void Dispose() => _http.Dispose();

    [WatchFact]
    public async Task LibreOffice_can_be_downloaded_for_every_pc()
    {
        Version version = OfficeDownload.ChooseVersion(await _http.GetStringAsync(OfficeDownload.Index));
        Note($"LibreOffice : {version}");
        foreach (bool isArm in new[] { false, true })
        {
            using HttpRequestMessage request = new(HttpMethod.Head, OfficeDownload.InstallerOf(version, isArm));
            using HttpResponseMessage response = await _http.SendAsync(request);
            Assert.True(response.IsSuccessStatusCode, $"{request.RequestUri} : {response.StatusCode}");
        }
    }

    [WatchTheory]
    [MemberData(nameof(Downloads))]
    public async Task An_extension_is_still_the_one_that_was_tried(string id)
    {
        AidDownload download = AidCatalog.LoadBuiltin().Find(id)!.Download!;
        string hash = Convert.ToHexStringLower(SHA256.HashData(await _http.GetByteArrayAsync(download.Address)));
        Note($"{id} : `{hash}`");
        Assert.True(hash == download.Sha256, $"L'empreinte a changé pour {id} ({download.Address}) : {hash}. L'essayer, puis la mettre dans catalog.json.");
    }

    /// <summary>Le résumé que GitHub affiche avec le résultat.</summary>
    private static void Note(string line)
    {
        if (Environment.GetEnvironmentVariable("GITHUB_STEP_SUMMARY") is { Length: > 0 } summary)
        {
            File.AppendAllText(summary, $"- {line}{Environment.NewLine}");
        }
    }
}

internal static class Watch
{
    public static string? Skip => Environment.GetEnvironmentVariable("PREAU_VEILLE") is null ? "Seulement pendant la veille : va sur Internet." : null;
}

internal sealed class WatchFactAttribute : FactAttribute
{
    public WatchFactAttribute() => Skip = Watch.Skip;
}

internal sealed class WatchTheoryAttribute : TheoryAttribute
{
    public WatchTheoryAttribute() => Skip = Watch.Skip;
}
