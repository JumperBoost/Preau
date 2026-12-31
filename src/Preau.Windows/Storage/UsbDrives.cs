using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace Preau.Windows.Storage;

/// <summary>Les clés et les disques branchés en USB. Windows annonce un gros disque externe comme un disque fixe.</summary>
public static partial class UsbDrives
{
    private const uint ShareAll = 3;
    private const uint OpenExisting = 3;
    private const uint QueryStorageProperty = 0x2D1400;
    private const int UsbBus = 7;

    /// <summary>Peut attendre qu'un lecteur se réveille : à ne pas appeler depuis un écran.</summary>
    public static IReadOnlyList<DriveInfo> List() => [.. DriveInfo.GetDrives().Where(IsUsable)];

    private static bool IsUsable(DriveInfo drive)
    {
        try
        {
            return drive.DriveType switch
            {
                DriveType.Removable => drive.IsReady,
                DriveType.Fixed => IsUsb(drive) && drive.IsReady,
                _ => false,
            };
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return false; // Retirée pendant la lecture.
        }
    }

    private static unsafe bool IsUsb(DriveInfo drive)
    {
        // Sans demander aucun droit sur le disque : un compte standard a le droit de poser cette question.
        using SafeFileHandle handle = CreateFile($@"\\.\{drive.Name[0]}:", 0, ShareAll, 0, OpenExisting, 0, 0);
        PropertyQuery query = default;
        StorageDevice device = default;
        return !handle.IsInvalid
            && DeviceIoControl(handle, QueryStorageProperty, &query, sizeof(PropertyQuery), &device, sizeof(StorageDevice), out _, 0)
            && device.BusType == UsbBus;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct PropertyQuery
    {
        public int PropertyId;
        public int QueryType;
        public int Extra;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct StorageDevice
    {
        public int Version;
        public int Size;
        public byte DeviceType;
        public byte DeviceTypeModifier;
        public byte RemovableMedia;
        public byte CommandQueueing;
        public int VendorOffset;
        public int ProductOffset;
        public int RevisionOffset;
        public int SerialOffset;
        public int BusType;
        public int RawLength;
    }

    [LibraryImport("kernel32.dll", EntryPoint = "CreateFileW", SetLastError = true, StringMarshalling = StringMarshalling.Utf16)]
    private static partial SafeFileHandle CreateFile(string name, uint access, uint share, nint security, uint disposition, uint flags, nint template);

    [LibraryImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static unsafe partial bool DeviceIoControl(SafeFileHandle device, uint code, void* input, int inputSize, void* output, int outputSize, out int returned, nint overlapped);
}
