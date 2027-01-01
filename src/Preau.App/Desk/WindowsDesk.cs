using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using Avalonia.Controls;
using Avalonia.Platform.Storage;
using Preau.Core;
using Preau.Core.Copies;
using Preau.Core.LibreOffice;
using Preau.Core.Link;
using Preau.Core.Locking;
using Preau.Core.Settings;
using Preau.Core.Storage;
using Preau.Windows.Accounts;
using Preau.Windows.Host;
using Preau.Windows.Install;
using Preau.Windows.Sessions;

namespace Preau.App.Desk;

internal sealed partial class WindowsDesk(PreauPaths paths, Func<TopLevel?> window) : IDesk
{
    private readonly LinkClient _link = new();
    private readonly CopyLibrary _copies = new(paths, TimeProvider.System);
    private readonly JsonStore<PreauSettings> _settings = new(paths.Settings, PreauJsonContext.Default.PreauSettings);

    public string Version => HealthChecker.PreauVersion;

    public SoftwareList Software { get; } = SoftwareList.Load(paths.Software);

    public Task<Reply> SendAsync(Request request, TimeSpan? timeout = null) => _link.SendAsync(request, timeout);

    public PreauSettings LoadSettings() => _settings.Read() ?? new PreauSettings();

    public void SaveSettings(PreauSettings settings)
    {
        _settings.Write(settings);
        _ = _link.SendAsync(new Request { Kind = RequestKind.ReloadSettings });
    }

    public Preferences LoadPreferences(string studentId) =>
        new JsonStore<Preferences>(paths.Preferences(studentId), PreauJsonContext.Default.Preferences).Read() ?? new Preferences();

    public IReadOnlyList<WindowsAccount> ListAccounts(string examAccount) => WindowsAccounts.List(ExamAccount.FindSid(examAccount));

    public bool IsInstalled(IReadOnlyList<string> programs) => HealthChecker.FindProgram(programs) is not null;

    public IReadOnlyList<StoredCopy> ListCopies(IEnumerable<string> studentIds) => _copies.List(studentIds);

    public IReadOnlyList<string> ListStudentFolders() => _copies.ListStudents();

    public IReadOnlyList<StoredCopy> ListDeletedCopies(IEnumerable<string> studentIds) => _copies.ListDeleted(studentIds);

    public void OpenCopy(StoredCopy copy) => Process.Start(new ProcessStartInfo("explorer.exe", $"\"{FilesOf(copy)}\""))?.Dispose();

    public Task<IReadOnlyList<UsbKey>> ListKeysAsync() => UsbKey.ListAsync();

    public Task<DeliveryResult> DeliverAsync(UsbKey key, StoredCopy copy, string studentName) => Task.Run(() =>
    {
        WorkFolder files = new(FilesOf(copy), paths.BlankSheet);
        IReadOnlyList<WorkFile> work = files.ListWork();
        string output = Path.Combine(Path.GetTempPath(), $"Preau-{Guid.NewGuid():N}");
        try
        {
            IReadOnlyList<WorkFile> pdfs = OfficeInstallation.Find() is { } office
                ? new OfficeSession(office, Path.Combine(output, "profil"), files.Path, Path.Combine(output, "pdf")).CreatePdfs(work, TimeSpan.FromSeconds(60))
                : [];
            return KeyDelivery.Deliver(key.Root, studentName, copy.Record.Start, [.. work, .. pdfs]);
        }
        finally
        {
            if (Directory.Exists(output))
            {
                Directory.Delete(output, recursive: true);
            }
        }
    });

    public async Task<string?> ChooseFileAsync()
    {
        if (window() is not { } owner)
        {
            return null;
        }

        IReadOnlyList<IStorageFile> files = await owner.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Choisir un logiciel ou une extension",
            SuggestedStartLocation = await FindProgramFilesAsync(owner),
            FileTypeFilter = [new FilePickerFileType("Aides") { Patterns = ["*.exe", "*.oxt"] }],
        });
        return files.Count == 0 ? null : files[0].TryGetLocalPath();
    }

    public async Task<string?> ChooseFolderAsync()
    {
        if (window() is not { } owner)
        {
            return null;
        }

        IReadOnlyList<IStorageFolder> folders = await owner.StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions
        {
            Title = "Choisir le dossier d'un logiciel",
            SuggestedStartLocation = await FindProgramFilesAsync(owner),
        });
        return folders.Count == 0 ? null : folders[0].TryGetLocalPath();
    }

    public IReadOnlyList<string> ListPrograms(string folder) =>
        [.. HealthChecker.FindAll(folder).Select(p => Path.GetRelativePath(folder, p)).Order(StringComparer.CurrentCultureIgnoreCase)];

    public string? FindWritable(string path) => ProgramRights.FindWritable(path);

    public void CopyExtension(string file, string name) => File.Copy(file, Path.Combine(paths.Extensions, name), overwrite: true);

    public async Task<bool> SaveReportAsync(PreauSettings settings)
    {
        if (window() is not { } owner)
        {
            return false;
        }

        IStorageFile? file = await owner.StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = "Enregistrer le rapport",
            SuggestedFileName = $"Rapport Préau {DateTime.Now:yyyy-MM-dd}.txt",
            DefaultExtension = "txt",
            SuggestedStartLocation = await owner.StorageProvider.TryGetWellKnownFolderAsync(WellKnownFolder.Desktop),
        });
        if (file?.TryGetLocalPath() is not { } path)
        {
            return false;
        }

        Reply status = await _link.SendAsync(new Request { Kind = RequestKind.Status });
        await Task.Run(() => File.WriteAllText(path, SupportReport.Write(paths, status, settings), Encoding.UTF8));
        Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{path}\""))?.Dispose();
        return true;
    }

    public void OpenPage(Uri address) => Process.Start(new ProcessStartInfo(address.AbsoluteUri) { UseShellExecute = true })?.Dispose();

    /// <summary>Par Windows, la fin de l'adresse serait oubliée : la page, la police et le thème. Le navigateur la reçoit donc directement.</summary>
    public void OpenHelp(string address)
    {
        string page = $"{new Uri(paths.Help).AbsoluteUri}/{address}";
        try
        {
            // Sinon, un Edge jamais ouvert montre son accueil au lieu de l'aide. L'option vient après l'adresse : Firefox saute ce qui suit une option inconnue.
            Process.Start(new ProcessStartInfo(FindBrowser(), $"\"{page}\" --no-first-run"))?.Dispose();
        }
        catch (Exception e) when (e is Win32Exception or InvalidOperationException)
        {
            OpenPage(new Uri(page)); // Un navigateur qui ne se laisse pas lancer ainsi : l'aide s'ouvre à sa première page.
        }
    }

    public void StartUpdate()
    {
        Process.Start(new ProcessStartInfo(paths.UpdateInstaller))?.Dispose();
        (window() as Window)?.Close();
    }

    public void StartRemoval() => Process.Start(new ProcessStartInfo(paths.App, PreauInstaller.RemoveArgument))?.Dispose();

    public bool StartManagement()
    {
        try
        {
            Process.Start(new ProcessStartInfo(paths.App, PreauInstaller.ManagementArgument) { UseShellExecute = true, Verb = "runas" })?.Dispose();
            return true;
        }
        catch (Win32Exception)
        {
            return false; // Mot de passe non donné : rien ne change.
        }
    }

    public void ShowSignIn() => WindowsSessions.ShowSignIn();

    private string FilesOf(StoredCopy copy) => _copies.Of(copy.StudentId).FilesPath(copy.Folder);

    private static Task<IStorageFolder?> FindProgramFilesAsync(TopLevel owner) =>
        owner.StorageProvider.TryGetFolderFromPathAsync(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles));

    /// <summary>Le programme du navigateur habituel, ou vide si Windows ne le dit pas.</summary>
    private static string FindBrowser()
    {
        const int executable = 2;
        char[] path = new char[1024];
        int length = path.Length;
        return AssocQueryString(0, executable, "https", "open", path, ref length) == 0 ? new string(path, 0, length - 1) : "";
    }

    [LibraryImport("shlwapi.dll", EntryPoint = "AssocQueryStringW", StringMarshalling = StringMarshalling.Utf16)]
    private static partial int AssocQueryString(int flags, int wanted, string association, string verb, [Out] char[] text, ref int length);
}
