using System.Diagnostics;
using Avalonia.Controls;
using Avalonia.Platform.Storage;
using Microsoft.Win32;
using Preau.Core;
using Preau.Core.Aids;
using Preau.Core.LibreOffice;
using Preau.Core.Link;
using Preau.Windows.Install;

namespace Preau.App.Kit;

/// <summary>La trousse de ce PC. À utiliser avec les droits d'administrateur.</summary>
internal sealed class WindowsKit(PreauPaths paths, AidCatalog catalog, Func<TopLevel?> window) : IKit
{
    private const string VoicesKey = @"SOFTWARE\Microsoft\Speech_OneCore\Voices\Tokens";

    private static readonly TimeSpan PollInterval = TimeSpan.FromMilliseconds(500);

    private readonly LinkClient _link = new();

    public async Task<IReadOnlyList<KitEntry>> ListAsync()
    {
        IReadOnlyList<InstallState> installing = PreauInstaller.IsInstalled
            ? (await _link.SendAsync(new Request { Kind = RequestKind.Status })).Installing
            : [];
        IReadOnlyList<KitEntry> entries = await Task.Run(List);
        return [.. entries.Select(e => e with { IsInstalling = installing.Any(i => i.Id == e.Id && i.IsRunning) })];
    }

    private IReadOnlyList<KitEntry> List() =>
    [
        new(InstallState.Office, "LibreOffice", "Écrire, avec le correcteur", OfficeInstallation.Find() is not null, KitAction.Install),
        .. catalog.All.Where(a => a.Kind == AidKind.LibreOfficeExtension).Select(a => new KitEntry(
            a.Id,
            a.Name,
            a.Description,
            ProfileBuilder.FindExtension(paths.Extensions, a) is not null,
            a.Download is null ? KitAction.ChooseFile : KitAction.Install)),
        new(AidIds.ReadAloud, "Voix française", "Celle de Windows, pour la lecture à voix haute", HasFrenchVoice(), KitAction.OpenSettings),
    ];

    /// <summary>Le service installe ; cet écran ne fait que suivre. S'il se ferme, l'installation continue.</summary>
    public async Task InstallAsync(string id, IProgress<string> progress)
    {
        Reply reply = await _link.SendAsync(new Request { Kind = RequestKind.Install, AidId = id });
        while (reply.Ok)
        {
            InstallState? state = reply.Installing.FirstOrDefault(i => i.Id == id);
            if (state is null)
            {
                return;
            }

            if (!state.IsRunning)
            {
                throw new InvalidOperationException(state.Problem);
            }

            progress.Report(state.Describe());
            await Task.Delay(PollInterval);
            reply = await _link.SendAsync(new Request { Kind = RequestKind.Status });
        }

        throw new InvalidOperationException(reply.Message);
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

    public Task ImportAsync(string id, string file) => Task.Run(() => ExtensionFile.Put(paths, catalog.Find(id)!, file));

    public void OpenSettings() => Process.Start(new ProcessStartInfo("ms-settings:speech") { UseShellExecute = true })?.Dispose();

    private static bool HasFrenchVoice()
    {
        using RegistryKey? voices = Registry.LocalMachine.OpenSubKey(VoicesKey);
        return voices?.GetSubKeyNames().Any(n => n.Contains("_frFR_", StringComparison.OrdinalIgnoreCase)) == true;
    }
}
