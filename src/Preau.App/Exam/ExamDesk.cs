using System.Runtime.InteropServices;
using Preau.Core;
using Preau.Core.Copies;
using Preau.Core.LibreOffice;
using Preau.Core.Link;
using Preau.Core.Settings;

namespace Preau.App.Exam;

/// <summary>Le vrai bureau de l'élève, avec les droits du compte de contrôle.</summary>
internal sealed partial class ExamDesk(PreauPaths paths, PreauSettings settings) : IExamDesk
{
    private readonly LinkClient _link = new();
    private readonly OfficeSession? _office = OfficeInstallation.Find() is { } office
        ? new OfficeSession(
            office,
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "LibreOffice", "4"),
            Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Preau", "Sortie"))
        : null;

    private WorkFolder Work => new(
        Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),
        paths.BlankSheet,
        new ExtraFolder(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "Documents"));

    public Task<Reply> SendAsync(Request request) => _link.SendAsync(request);

    public Task PrepareOfficeAsync(ExamMode mode) => Task.Run(() => _office?.UseProfile(Path.Combine(paths.Profiles, mode.Id)));

    public Task OpenSheetAsync() => Task.Run(() =>
    {
        WorkFolder work = Work;
        string sheet = work.ListWork().Where(f => OfficeSession.CanOpen(f.FullPath)).OrderByDescending(f => f.Modified).FirstOrDefault()?.FullPath
            ?? work.EnsureBlankSheet("Ma copie.odt");
        _office?.Open(sheet, TimeSpan.FromSeconds(60));
    });

    public Task<bool> SaveChangedAsync() => Task.Run(() =>
    {
        try
        {
            return _office?.SaveChanged(TimeSpan.FromSeconds(30)) ?? true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.ComponentModel.Win32Exception)
        {
            return false;
        }
    });

    public Task<SavedWork> SaveAllAsync(DateTimeOffset start) => Task.Run(() =>
    {
        WorkFolder work = Work;
        OfficeOutput done = _office?.SaveAll(() => work.ListEditedSince(start), TimeSpan.FromSeconds(30)) ?? new OfficeOutput([], true);
        return new SavedWork(work.ListEditedSince(start), done.Pdfs, done.IsComplete);
    });

    public UsbKey? FindKey() => UsbKey.Find();

    public Task<DeliveryResult> DeliverAsync(UsbKey key, DateTimeOffset start, SavedWork work) =>
        Task.Run(() => KeyDelivery.Deliver(key.Root, settings.StudentName, start, [.. work.Files, .. work.Pdfs]));

    public int? ReadBattery()
    {
        const byte unknown = 255;
        return OperatingSystem.IsWindows() && GetSystemPowerStatus(out PowerStatus status) && status.OnLine == 0 && status.Percent != unknown
            ? status.Percent
            : null;
    }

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
