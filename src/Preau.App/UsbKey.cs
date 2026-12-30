namespace Preau.App;

/// <summary>Une clé USB branchée.</summary>
internal sealed record UsbKey(string Root)
{
    public static UsbKey? Find() =>
        DriveInfo.GetDrives().FirstOrDefault(d => d is { DriveType: DriveType.Removable, IsReady: true }) is { } drive
            ? new UsbKey(drive.RootDirectory.FullName)
            : null;
}
