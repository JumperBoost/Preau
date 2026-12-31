using System.Runtime.InteropServices;
using Preau.Core;
using Preau.Core.Copies;
using Preau.Core.LibreOffice;
using Preau.Core.Link;
using Preau.Core.Settings;
using Preau.Core.Storage;
using Preau.Windows.Sessions;

namespace Preau.App.Exam;

/// <summary>Le vrai bureau de l'élève, avec les droits du compte de contrôle.</summary>
internal sealed partial class ExamDesk(PreauPaths paths) : IExamDesk
{
    private readonly LinkClient _link = new();

    /// <summary>Cherché à nouveau tant qu'il manque : Gestion a pu l'installer entre-temps.</summary>
    private OfficeSession? Office => field ??= OfficeInstallation.Find() is { } office
        ? new OfficeSession(
            office,
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "LibreOffice", "4"),
            Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Preau", "Sortie"))
        : null;

    public bool HasOffice => Office is not null;

    private WorkFolder Work => WorkFolder.OfAccount(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), paths.BlankSheet);

    /// <summary>Le service ne voit pas l'écran : les fenêtres ouvertes lui sont données au passage, il ferme celles qui n'ont rien à faire là.</summary>
    public Task<Reply> SendAsync(Request request) =>
        _link.SendAsync(request.Kind == RequestKind.Status ? request with { Windows = TitledWindows.ListPrograms() } : request);

    /// <summary>Paint est bloqué de toute façon, et sans lui « Nouveau » ne propose plus d'image.</summary>
    public Task PrepareSessionAsync() => TryAsync(() => UserPackages.Remove(UserPackages.Paint));

    public Task KeepOldNotepadAsync() => TryAsync(TextFiles.UseOldNotepad);

    public Task PrepareOfficeAsync(ExamMode mode) => TryAsync(() => Office?.UseProfile(Path.Combine(paths.Profiles, mode.Id)));

    public Task OpenSheetAsync() => TryAsync(() =>
    {
        WorkFolder work = Work;
        string sheet = work.ListWork().Where(f => OfficeSession.CanOpen(f.FullPath)).OrderByDescending(f => f.Modified).FirstOrDefault()?.FullPath
            ?? work.EnsureBlankSheet("Ma copie.odt");
        Office?.Open(sheet, TimeSpan.FromSeconds(60));
    });

    public async Task<bool> SaveChangedAsync()
    {
        bool saved = true;
        return await TryAsync(() => saved = Office?.SaveChanged(TimeSpan.FromSeconds(30)) ?? true) && saved;
    }

    public async Task<SavedWork> SaveAllAsync(DateTimeOffset start)
    {
        WorkFolder work = Work;
        OfficeOutput done = new([], IsComplete: Office is null);
        await TryAsync(() => done = Office?.SaveAll(() => work.ListEditedSince(start), TimeSpan.FromSeconds(30)) ?? done);
        return new SavedWork(work.ListEditedSince(start), done.Pdfs, done.IsComplete);
    }

    public Task<string?> FindUnsavedAsync() => Task.Run(TitledWindows.FindUnsaved);

    public Task<IReadOnlyList<UsbKey>> ListKeysAsync() => UsbKey.ListAsync();

    public Preferences LoadPreferences(string studentId) =>
        new JsonStore<Preferences>(paths.Preferences(studentId), PreauJsonContext.Default.Preferences).Read() ?? new Preferences();

    public Task<DeliveryResult> DeliverAsync(UsbKey key, string studentName, DateTimeOffset start, SavedWork work) =>
        Task.Run(() => KeyDelivery.Deliver(key.Root, studentName, start, [.. work.Files, .. work.Pdfs]));

    public Task<bool> KeepExplorerInPlaceAsync() => Task.Run(ExplorerWindows.KeepInPlace);

    public int? ReadBattery()
    {
        const byte unknown = 255;
        return OperatingSystem.IsWindows() && GetSystemPowerStatus(out PowerStatus status) && status.OnLine == 0 && status.Percent != unknown
            ? status.Percent
            : null;
    }

    /// <summary>Un fichier retenu par Windows ne laisse jamais l'élève devant un écran qui attend.</summary>
    private static Task<bool> TryAsync(Action action) => Task.Run(() =>
    {
        try
        {
            action();
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            return false;
        }
    });

    [StructLayout(LayoutKind.Sequential)]
    private struct PowerStatus
    {
        public byte OnLine;
        public byte Flags;
        public byte Percent;
        public byte Saver;
        public int Remaining;
        public int Full;
    }

    [LibraryImport("kernel32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GetSystemPowerStatus(out PowerStatus status);
}
