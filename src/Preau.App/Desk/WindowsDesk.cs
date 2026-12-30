using System.ComponentModel;
using System.Diagnostics;
using Avalonia.Controls;
using Avalonia.Input.Platform;
using Avalonia.Platform.Storage;
using Preau.Core;
using Preau.Core.Copies;
using Preau.Core.LibreOffice;
using Preau.Core.Link;
using Preau.Core.Locking;
using Preau.Core.Settings;
using Preau.Core.Storage;
using Preau.Windows.Host;
using Preau.Windows.Install;
using Preau.Windows.Sessions;

namespace Preau.App.Desk;

internal sealed class WindowsDesk(PreauPaths paths, Func<TopLevel?> window) : IDesk
{
    private readonly LinkClient _link = new();
    private readonly CopyVault _vault = new(paths.Copies);

    public string Version => HealthChecker.PreauVersion;

    public SoftwareList Software { get; } = SoftwareList.Load(paths.Software);

    public Task<Reply> SendAsync(Request request, TimeSpan? timeout = null) => _link.SendAsync(request, timeout);

    public bool IsInstalled(IReadOnlyList<string> programs) => HealthChecker.FindProgram(programs) is not null;

    public IReadOnlyList<StoredCopy> ListCopies() => _vault.List();

    public void OpenCopy(string folder) => Open(_vault.FilesPath(folder));

    public void OpenAllCopies() => Open(paths.Copies);

    public UsbKey? FindKey() => UsbKey.Find();

    public Task<DeliveryResult> DeliverAsync(UsbKey key, StoredCopy copy, string studentName) => Task.Run(() =>
    {
        WorkFolder files = new(_vault.FilesPath(copy.Folder), paths.BlankSheet);
        IReadOnlyList<WorkFile> work = files.ListWork();
        string output = Path.Combine(Path.GetTempPath(), $"Preau-{Guid.NewGuid():N}");
        try
        {
            IReadOnlyList<WorkFile> pdfs = OfficeInstallation.Find() is { } office
                ? new OfficeSession(office, Path.Combine(output, "profil"), files.Path, Path.Combine(output, "pdf")).CreatePdfs(work, TimeSpan.FromSeconds(60))
                : [];
            DeliveryResult result = KeyDelivery.Deliver(key.Root, studentName, copy.Record.Start, [.. work, .. pdfs]);
            if (result.Succeeded)
            {
                _vault.WriteRecord(copy.Folder, copy.Record with { DeliveredToKey = true });
            }

            return result;
        }
        finally
        {
            if (Directory.Exists(output))
            {
                Directory.Delete(output, recursive: true);
            }
        }
    });

    public void SaveSettings(PreauSettings settings)
    {
        new JsonStore<PreauSettings>(paths.Settings, PreauJsonContext.Default.PreauSettings).Write(settings);
        _ = _link.SendAsync(new Request { Kind = RequestKind.ReloadSettings });
    }

    public async Task<string?> ChooseFileAsync(bool withExtensions)
    {
        if (window() is not { } owner)
        {
            return null;
        }

        IReadOnlyList<IStorageFile> files = await owner.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = withExtensions ? "Choisir un logiciel ou une extension" : "Choisir un logiciel",
            SuggestedStartLocation = await owner.StorageProvider.TryGetFolderFromPathAsync(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles)),
            FileTypeFilter = [new FilePickerFileType("Aides") { Patterns = withExtensions ? ["*.exe", "*.oxt"] : ["*.exe"] }],
        });
        return files.Count == 0 ? null : files[0].TryGetLocalPath();
    }

    public void CopyExtension(string file, string name) => File.Copy(file, Path.Combine(paths.Extensions, name), overwrite: true);

    public Task CopyTextAsync(string text) => window()?.Clipboard?.SetTextAsync(text) ?? Task.CompletedTask;

    public void StartUpdate()
    {
        Process.Start(new ProcessStartInfo(paths.UpdateInstaller))?.Dispose();
        (window() as Window)?.Close();
    }

    public void StartRemoval() => Process.Start(new ProcessStartInfo(paths.App, PreauInstaller.RemoveArgument))?.Dispose();

    public void StartManagement()
    {
        try
        {
            Process.Start(new ProcessStartInfo(paths.App, PreauInstaller.ManagementArgument) { UseShellExecute = true, Verb = "runas" })?.Dispose();
        }
        catch (Win32Exception)
        {
            // Mot de passe non donné : rien ne change.
        }
    }

    public void ShowSignIn() => WindowsSessions.ShowSignIn();

    private static void Open(string folder) => Process.Start(new ProcessStartInfo("explorer.exe", $"\"{folder}\""))?.Dispose();
}
