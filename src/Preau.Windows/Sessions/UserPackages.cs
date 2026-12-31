using System.Runtime.InteropServices;

namespace Preau.Windows.Sessions;

/// <summary>
/// Les applications du Store, pour le compte ouvert seulement. Le nouveau Bloc-notes corrige l'orthographe et propose une IA :
/// une fois retiré du compte de contrôle, Windows ouvre les fichiers texte avec l'ancien, qui ne fait ni l'un ni l'autre.
/// </summary>
public static unsafe partial class UserPackages
{
    public const string Notepad = "Microsoft.WindowsNotepad_8wekyb3d8bbwe";

    private const uint Success = 0;
    private const uint InsufficientBuffer = 122;

    private static readonly Guid ManagerInterface = new("9A7D4B65-5E8F-4FC7-A2E5-7F6925CB8B53"); // IPackageManager

    /// <summary>Demande à Windows de retirer l'application, sans attendre la fin.</summary>
    /// <returns>Faux si elle n'est pas là, ou si Windows refuse.</returns>
    public static bool Remove(string family)
    {
        if (!OperatingSystem.IsWindows() || Find(family) is not { } fullName)
        {
            return false;
        }

        const string manager = "Windows.Management.Deployment.PackageManager";
        const int removePackage = 8; // Après les six méthodes d'IInspectable, puis AddPackageAsync et UpdatePackageAsync.
        _ = RoInitialize(1);
        nint className = 0;
        nint name = 0;
        nint instance = 0;
        nint packages = 0;
        nint operation = 0;
        try
        {
            if (WindowsCreateString(manager, manager.Length, out className) < 0
                || WindowsCreateString(fullName, fullName.Length, out name) < 0
                || RoActivateInstance(className, out instance) < 0
                || Marshal.QueryInterface(instance, in ManagerInterface, out packages) < 0)
            {
                return false;
            }

            nint* methods = *(nint**)packages;
            return ((delegate* unmanaged<nint, nint, nint*, int>)methods[removePackage])(packages, name, &operation) >= 0;
        }
        finally
        {
            foreach (nint pointer in (ReadOnlySpan<nint>)[operation, packages, instance])
            {
                if (pointer != 0)
                {
                    Marshal.Release(pointer);
                }
            }

            _ = WindowsDeleteString(name);
            _ = WindowsDeleteString(className);
        }
    }

    /// <returns>Le nom complet, avec la version, ou null si ce compte n'a pas l'application.</returns>
    public static string? Find(string family)
    {
        uint count = 0;
        uint length = 0;
        if (GetPackagesByPackageFamily(family, ref count, null, ref length, null) != InsufficientBuffer || count == 0)
        {
            return null;
        }

        char** names = stackalloc char*[(int)count];
        char[] buffer = new char[length];
        fixed (char* text = buffer)
        {
            return GetPackagesByPackageFamily(family, ref count, names, ref length, text) == Success ? new string(names[0]) : null;
        }
    }

    [LibraryImport("kernel32.dll", StringMarshalling = StringMarshalling.Utf16)]
    private static partial uint GetPackagesByPackageFamily(string family, ref uint count, char** names, ref uint length, char* buffer);

    [LibraryImport("combase.dll")]
    private static partial int RoInitialize(int type);

    [LibraryImport("combase.dll")]
    private static partial int RoActivateInstance(nint className, out nint instance);

    [LibraryImport("combase.dll", StringMarshalling = StringMarshalling.Utf16)]
    private static partial int WindowsCreateString(string text, int length, out nint handle);

    [LibraryImport("combase.dll")]
    private static partial int WindowsDeleteString(nint handle);
}
