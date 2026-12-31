using System.IO.Compression;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using Preau.Core;
using Preau.Core.Aids;
using Preau.Windows.Install;

namespace Preau.Windows.Tests;

public sealed class KitInstallerTests : IDisposable
{
    private readonly PreauPaths _paths = new(Path.Combine(Path.GetTempPath(), Path.GetRandomFileName()), Path.GetTempPath());

    public void Dispose() => Directory.Delete(_paths.Data, recursive: true);

    [Fact]
    public async Task A_short_network_cut_does_not_stop_an_installation()
    {
        Directory.CreateDirectory(_paths.Internal);
        Directory.CreateDirectory(_paths.Extensions);
        using MemoryStream content = new();
        using (ZipArchive archive = new(content, ZipArchiveMode.Create, leaveOpen: true))
        {
            archive.CreateEntry("META-INF/manifest.xml");
        }

        using TcpListener site = new(IPAddress.Loopback, 0);
        site.Start();
        Task serving = ServeAsync(site, content.ToArray());
        Aid aid = new()
        {
            Id = "essai",
            Name = "Essai",
            Description = "Une extension",
            Kind = AidKind.LibreOfficeExtension,
            ExtensionNames = ["essai"],
            Download = new AidDownload(new Uri($"http://127.0.0.1:{((IPEndPoint)site.LocalEndpoint).Port}/essai.oxt"), Convert.ToHexString(SHA256.HashData(content.ToArray()))),
        };
        TaskCompletionSource installed = new();
        using KitInstaller kit = new(_paths, () => new AidCatalog([aid]), installed.SetResult, _ => { }, CancellationToken.None);

        Assert.True(kit.Start("essai"));
        await installed.Task.WaitAsync(TimeSpan.FromSeconds(30));
        await serving;

        Assert.Empty(kit.States);
        Assert.True(File.Exists(Path.Combine(_paths.Extensions, "essai.oxt")));
    }

    /// <summary>S'arrête au milieu du fichier la première fois, l'envoie entier la deuxième.</summary>
    private static async Task ServeAsync(TcpListener site, byte[] file)
    {
        foreach (int length in new[] { file.Length / 2, file.Length })
        {
            using TcpClient client = await site.AcceptTcpClientAsync();
            NetworkStream stream = client.GetStream();
            _ = await stream.ReadAsync(new byte[4096]);
            await stream.WriteAsync(Encoding.ASCII.GetBytes($"HTTP/1.1 200 OK\r\nContent-Length: {file.Length}\r\nConnection: close\r\n\r\n"));
            await stream.WriteAsync(file.AsMemory(0, length));
        }
    }
}
