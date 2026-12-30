using System.Diagnostics;
using System.IO.Compression;
using System.Security.Cryptography;
using Avalonia.Controls;
using Avalonia.Platform.Storage;
using Microsoft.Win32;
using Preau.Core;
using Preau.Core.Aids;
using Preau.Core.LibreOffice;
using Preau.Windows.Install;

namespace Preau.App.Kit;

/// <summary>La trousse de ce PC. À utiliser avec les droits d'administrateur.</summary>
internal sealed class WindowsKit(PreauPaths paths, AidCatalog catalog, Func<TopLevel?> window) : IKit
{
    private const string OfficeId = "libreoffice";
    private const string VoicesKey = @"SOFTWARE\Microsoft\Speech_OneCore\Voices\Tokens";

    public Task<IReadOnlyList<KitEntry>> ListAsync() => Task.Run<IReadOnlyList<KitEntry>>(() =>
    [
        new(OfficeId, "LibreOffice", "Écrire, avec le correcteur", OfficeInstallation.Find() is not null, KitAction.Install),
        new(AidIds.ReadAloud, "Voix haute", "Voix française, hors ligne", HasFrenchVoice(), KitAction.OpenSettings),
        .. catalog.All.Where(a => a.Kind == AidKind.LibreOfficeExtension).Select(a => new KitEntry(
            a.Id,
            a.Name,
            a.Description,
            ProfileBuilder.FindExtension(paths.Extensions, a) is not null,
            a.Download is null ? KitAction.ChooseFile : KitAction.Install)),
    ]);

    public async Task InstallAsync(string id, IProgress<double> progress)
    {
        using Downloads downloads = new();
        if (id == OfficeId)
        {
            await downloads.InstallOfficeAsync(paths.Internal, progress);
            return;
        }

        Aid aid = catalog.Find(id)!;
        AidDownload download = aid.Download!;
        string file = Path.Combine(paths.Internal, aid.Id + ".tmp");
        try
        {
            await downloads.SaveAsync(download.Address, file, progress);
            using (FileStream stream = File.OpenRead(file))
            {
                string hash = Convert.ToHexString(await SHA256.HashDataAsync(stream));
                if (!hash.Equals(download.Sha256, StringComparison.OrdinalIgnoreCase))
                {
                    throw new InvalidDataException("Le fichier reçu n'est pas celui attendu. Il n'a pas été installé.");
                }
            }

            await ImportAsync(id, file);
        }
        finally
        {
            File.Delete(file);
        }
    }

    public async Task<string?> ChooseFileAsync()
    {
        if (window() is not { } owner)
        {
            return null;
        }

        IReadOnlyList<IStorageFile> files = await owner.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Choisir l'extension",
            FileTypeFilter = [new FilePickerFileType("Extension LibreOffice") { Patterns = ["*.oxt"] }],
        });
        return files.Count == 0 ? null : files[0].TryGetLocalPath();
    }

    public Task ImportAsync(string id, string file) => Task.Run(() =>
    {
        Aid aid = catalog.Find(id)!;
        CheckExtension(file);
        string waiting = Path.Combine(paths.Extensions, aid.ExtensionNames[0] + ".nouveau");
        File.Copy(file, waiting, overwrite: true); // L'ancienne reste tant que la nouvelle n'est pas arrivée.
        while (ProfileBuilder.FindExtension(paths.Extensions, aid) is { } old)
        {
            File.Delete(old);
        }

        File.Move(waiting, Path.Combine(paths.Extensions, aid.ExtensionNames[0] + ".oxt"));
    });

    public void OpenSettings() => Process.Start(new ProcessStartInfo("ms-settings:speech") { UseShellExecute = true })?.Dispose();

    private static void CheckExtension(string file)
    {
        try
        {
            using ZipArchive archive = ZipFile.OpenRead(file);
            if (archive.GetEntry("META-INF/manifest.xml") is not null)
            {
                return;
            }
        }
        catch (InvalidDataException)
        {
            // Pas une archive : même message.
        }

        throw new InvalidDataException("Ce fichier n'est pas une extension de LibreOffice.");
    }

    private static bool HasFrenchVoice()
    {
        using RegistryKey? voices = Registry.LocalMachine.OpenSubKey(VoicesKey);
        return voices?.GetSubKeyNames().Any(n => n.Contains("_frFR_", StringComparison.OrdinalIgnoreCase)) == true;
    }
}
