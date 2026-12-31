using System.Net;
using System.Security.Cryptography;
using System.Text;
using Preau.Core.Locking;
using Preau.Core.Updates;

namespace Preau.Core.Tests;

public sealed class UpdateTests : IDisposable
{
    private readonly ECDsa _key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
    private readonly TemporaryFolder _folder = new();
    private readonly PreauPaths _paths;
    private readonly FakeGitHub _web = new();
    private readonly byte[] _installer = Encoding.UTF8.GetBytes("abcd");

    public UpdateTests()
    {
        _paths = new PreauPaths(_folder.Path, _folder.Path);
        Directory.CreateDirectory(_paths.Internal);
        Publish(Updater.SoftwareSource, "logiciels.json", List(1));
        Publish(Updater.ProgramSource, "mise-a-jour.json", Manifest());
        _web.Files[new Uri(Updater.ProgramSource, "Preau.exe")] = _installer;
    }

    public void Dispose()
    {
        _key.Dispose();
        _folder.Dispose();
    }

    [Theory]
    [InlineData("0.1.0", true)]
    [InlineData("0.1.9.0", true)]
    [InlineData("0.2.0", false)]
    [InlineData("0.2.0.0", false)]
    [InlineData("0.10.0", false)]
    public async Task Only_a_newer_version_is_downloaded(string current, bool isNewer)
    {
        UpdateStatus status = await RunAsync(current);

        Assert.Null(status.Problem);
        Assert.Equal(isNewer ? "0.2.0" : null, status.Ready);
        Assert.Equal(isNewer, File.Exists(_paths.UpdateInstaller));
    }

    [Theory]
    [InlineData(0, 19, false)]
    [InlineData(0, 21, true)]
    [InlineData(0, -1, true)] // L'horloge du PC a reculé.
    [InlineData(1, 0.1, true)]
    [InlineData(4, 0.5, false)]
    [InlineData(9, 1.1, true)]
    public void A_failed_search_comes_back_sooner(int failures, double hours, bool isDue)
    {
        DateTimeOffset now = new(2027, 1, 5, 12, 0, 0, TimeSpan.Zero);
        UpdateStatus status = new() { Checked = now.AddHours(-hours), Failures = failures, Problem = failures > 0 ? "Pas d'Internet." : null };

        Assert.Equal(isDue, status.IsSearchDue(now, new Version(0, 1, 0)));
    }

    [Fact]
    public void A_ready_version_is_launched_once()
    {
        DateTimeOffset now = new(2027, 1, 5, 12, 0, 0, TimeSpan.Zero);
        UpdateStatus status = new() { Checked = now, Ready = "0.2.0" };
        Assert.True(status.IsInstallDue(new Version(0, 1, 0)));
        Assert.False((status with { Tried = now }).IsInstallDue(new Version(0, 1, 0)));

        // Elle vient de s'installer : une nouvelle recherche dira que tout est à jour.
        Assert.False(status.IsInstallDue(new Version(0, 2, 0)));
        Assert.True(status.IsSearchDue(now, new Version(0, 2, 0)));
    }

    [Fact]
    public async Task An_installer_still_running_is_not_a_problem()
    {
        Directory.CreateDirectory(_paths.UpdateInstaller); // Comme un programme ouvert, il refuse d'être effacé.

        UpdateStatus status = await RunAsync("0.2.0");

        Assert.Null(status.Problem);
        Assert.Null(status.Ready);
    }

    [Fact]
    public async Task A_version_already_there_is_not_downloaded_again()
    {
        await RunAsync();
        _web.Files.Remove(new Uri(Updater.ProgramSource, "Preau.exe"));

        Assert.Equal("0.2.0", (await RunAsync()).Ready);
    }

    [Fact]
    public async Task Nothing_published_yet_is_not_a_problem()
    {
        _web.Files.Clear();

        UpdateStatus status = await RunAsync();

        Assert.Null(status.Problem);
        Assert.Null(status.Ready);
    }

    [Fact]
    public async Task An_unknown_key_is_refused()
    {
        using ECDsa other = ECDsa.Create(ECCurve.NamedCurves.nistP256);

        UpdateStatus status = await RunAsync(keys: [other.ExportSubjectPublicKeyInfoPem()]);

        Assert.Contains("pas signée", status.Problem, StringComparison.Ordinal);
        Assert.Null(status.Ready);
        Assert.False(File.Exists(_paths.UpdateInstaller));
        Assert.False(File.Exists(_paths.Software));
    }

    [Fact]
    public async Task A_changed_description_is_refused()
    {
        _web.Files[new Uri(Updater.ProgramSource, "mise-a-jour.json")] = Manifest(version: "0.3.0");

        Assert.Contains("pas signée", (await RunAsync()).Problem, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Keys_can_be_replaced()
    {
        using ECDsa old = ECDsa.Create(ECCurve.NamedCurves.nistP256);

        Assert.Equal("0.2.0", (await RunAsync(keys: [old.ExportSubjectPublicKeyInfoPem(), _key.ExportSubjectPublicKeyInfoPem()])).Ready);
    }

    [Theory]
    [InlineData("abce")]
    [InlineData("abcdef")]
    public async Task A_damaged_installer_is_not_kept(string received)
    {
        _web.Files[new Uri(Updater.ProgramSource, "Preau.exe")] = Encoding.UTF8.GetBytes(received);

        UpdateStatus status = await RunAsync();

        Assert.NotNull(status.Problem);
        Assert.Null(status.Ready);
    }

    [Fact]
    public async Task Without_internet_nothing_changes()
    {
        _web.IsOffline = true;

        Assert.StartsWith("GitHub n'a pas répondu", (await RunAsync()).Problem, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Without_a_key_nothing_is_asked()
    {
        Assert.NotNull((await RunAsync(keys: [])).Problem);
        Assert.Equal(0, _web.Requests);
    }

    [Theory]
    [InlineData(1, false)]
    [InlineData(9, true)]
    public async Task Only_a_newer_software_list_is_kept(int version, bool isKept)
    {
        Publish(Updater.SoftwareSource, "logiciels.json", List(version));

        await RunAsync();

        Assert.Equal(isKept, File.Exists(_paths.Software));
        Assert.Equal(isKept ? version : SoftwareList.LoadBuiltin().Version, SoftwareList.Load(_paths.Software).Version);
    }

    [Theory]
    [InlineData("../x.exe")]
    [InlineData("a\\\\x.exe")]
    [InlineData("https://exemple.fr/x.exe")]
    [InlineData("x.msi")]
    public void A_strange_file_name_is_refused(string name) => Assert.Throws<InvalidDataException>(() => UpdateManifest.ReadIfNewer(Manifest(file: name), new Version(0, 1, 0)));

    [Fact]
    public void A_strange_version_or_size_is_refused()
    {
        Assert.Throws<InvalidDataException>(() => UpdateManifest.ReadIfNewer(Manifest(version: "2"), new Version(0, 1, 0)));
        Assert.Throws<InvalidDataException>(() => UpdateManifest.ReadIfNewer(Manifest(size: 0), new Version(0, 1, 0)));
        Assert.Throws<InvalidDataException>(() => UpdateManifest.ReadIfNewer(Manifest(size: long.MaxValue), new Version(0, 1, 0)));
    }

    /// <summary>Avant de publier, GitHub vérifie que Préau acceptera ce qui vient d'être signé. PREAU_PUBLICATION donne le dossier.</summary>
    [PublicationFact]
    public void Published_files_are_signed_with_a_known_key()
    {
        string folder = Environment.GetEnvironmentVariable(PublicationFactAttribute.Folder)!;
        string[] signatures = Directory.GetFiles(folder, "*.sig");
        Assert.NotEmpty(signatures);
        Assert.All(signatures, s => Assert.True(TrustedKeys.IsSigned(TrustedKeys.Current, File.ReadAllBytes(s[..^4]), File.ReadAllBytes(s))));
        if (File.Exists(Path.Combine(folder, "mise-a-jour.json")))
        {
            UpdateManifest update = UpdateManifest.ReadIfNewer(File.ReadAllBytes(Path.Combine(folder, "mise-a-jour.json")), new Version(0, 0, 0))!;
            Assert.True(update.Matches(Path.Combine(folder, update.FileName)));
        }
    }

    private static byte[] List(int version) => Encoding.UTF8.GetBytes(
        $$"""{ "version": {{version}}, "allowed": [], "blockedPaths": [], "allowedPublishers": [] }""");

    private byte[] Manifest(string version = "0.2.0", string file = "Preau.exe", long size = 4) => Encoding.UTF8.GetBytes(
        $$"""{ "version": "{{version}}", "fileName": "{{file}}", "size": {{size}}, "sha256": "{{Convert.ToHexString(SHA256.HashData(_installer))}}" }""");

    private void Publish(Uri source, string name, byte[] data)
    {
        _web.Files[new Uri(source, name)] = data;
        _web.Files[new Uri(source, name + ".sig")] = _key.SignData(data, HashAlgorithmName.SHA256, DSASignatureFormat.Rfc3279DerSequence);
    }

    private async Task<UpdateStatus> RunAsync(string current = "0.1.0", IReadOnlyList<string>? keys = null)
    {
        using HttpClient http = new(_web, disposeHandler: false);
        return await new Updater(http, _paths, keys ?? [_key.ExportSubjectPublicKeyInfoPem()], TimeProvider.System)
            .RunAsync(Version.Parse(current), CancellationToken.None);
    }

    private sealed class FakeGitHub : HttpMessageHandler
    {
        public Dictionary<Uri, byte[]> Files { get; } = [];

        public bool IsOffline { get; set; }

        public int Requests { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Requests++;
            if (IsOffline)
            {
                throw new HttpRequestException("Pas de réseau.");
            }

            return Task.FromResult(Files.TryGetValue(request.RequestUri!, out byte[]? data)
                ? new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(data) }
                : new HttpResponseMessage(HttpStatusCode.NotFound));
        }
    }
}

/// <summary>Un essai qui n'a de sens que pendant une publication.</summary>
internal sealed class PublicationFactAttribute : FactAttribute
{
    public const string Folder = "PREAU_PUBLICATION";

    public PublicationFactAttribute()
    {
        if (Environment.GetEnvironmentVariable(Folder) is null)
        {
            Skip = "Seulement pendant une publication.";
        }
    }
}
