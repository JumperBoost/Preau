using System.Security.Cryptography;
using System.Text;
using Preau.Core.Updates;

namespace Preau.Core.Tests;

public sealed class UpdateTests : IDisposable
{
    private readonly ECDsa _key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
    private readonly TemporaryFolder _folder = new();

    public void Dispose()
    {
        _key.Dispose();
        _folder.Dispose();
    }

    private static byte[] Manifest(string version = "0.2.0", string file = "Preau-0.2.0.msi", long size = 4) =>
        Encoding.UTF8.GetBytes($$"""{ "version": "{{version}}", "fileName": "{{file}}", "size": {{size}}, "sha256": "{{new string('0', 64)}}" }""");

    private byte[] Sign(byte[] data) => _key.SignData(data, HashAlgorithmName.SHA256, DSASignatureFormat.Rfc3279DerSequence);

    private UpdateManifest? Check(byte[] manifest, string current = "0.1.0") =>
        new UpdateVerifier([_key.ExportSubjectPublicKeyInfoPem()]).Check(manifest, Sign(manifest), Version.Parse(current));

    [Theory]
    [InlineData("0.1.0", true)]
    [InlineData("0.1.9.0", true)]
    [InlineData("0.2.0", false)]
    [InlineData("0.2.0.0", false)]
    [InlineData("0.10.0", false)]
    public void Only_a_newer_version_is_installed(string current, bool installed) =>
        Assert.Equal(installed, Check(Manifest(), current) is not null);

    [Fact]
    public void An_unknown_key_or_a_changed_file_is_refused()
    {
        byte[] manifest = Manifest();
        byte[] signature = Sign(manifest);
        using ECDsa other = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        Assert.Throws<CryptographicException>(() => new UpdateVerifier([other.ExportSubjectPublicKeyInfoPem()]).Check(manifest, signature, new Version(0, 1, 0)));
        Assert.Throws<CryptographicException>(() => new UpdateVerifier([]).Check(manifest, signature, new Version(0, 1, 0)));
        manifest[14]++;
        Assert.Throws<CryptographicException>(() => new UpdateVerifier([_key.ExportSubjectPublicKeyInfoPem()]).Check(manifest, signature, new Version(0, 1, 0)));
    }

    [Fact]
    public void Keys_can_be_replaced()
    {
        using ECDsa old = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        byte[] manifest = Manifest();
        UpdateVerifier verifier = new([old.ExportSubjectPublicKeyInfoPem(), _key.ExportSubjectPublicKeyInfoPem()]);
        Assert.NotNull(verifier.Check(manifest, Sign(manifest), new Version(0, 1, 0)));
    }

    [Theory]
    [InlineData("../x.msi")]
    [InlineData("a\\\\x.msi")]
    [InlineData("https://exemple.fr/x.msi")]
    [InlineData("x.exe")]
    public void A_strange_file_name_is_refused(string name) => Assert.Throws<InvalidDataException>(() => Check(Manifest(file: name)));

    [Fact]
    public void A_strange_version_or_size_is_refused()
    {
        Assert.Throws<InvalidDataException>(() => Check(Manifest(version: "2")));
        Assert.Throws<InvalidDataException>(() => Check(Manifest(size: 0)));
        Assert.Throws<InvalidDataException>(() => Check(Manifest(size: long.MaxValue)));
    }

    [Fact]
    public void A_damaged_installer_is_detected()
    {
        string file = _folder.Write("a.msi", "abcd");
        UpdateManifest update = new() { Version = "1.0.0", FileName = "a.msi", Size = 4, Sha256 = Convert.ToHexString(SHA256.HashData("abcd"u8)) };
        Assert.True(UpdateVerifier.IsIntact(file, update));
        _folder.Write("a.msi", "abce");
        Assert.False(UpdateVerifier.IsIntact(file, update));
        Assert.False(UpdateVerifier.IsIntact(file + "x", update));
    }
}
