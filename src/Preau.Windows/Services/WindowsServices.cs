using System.Globalization;
using System.Runtime.InteropServices;
using Microsoft.Win32;
using Preau.Core.Changes;

namespace Preau.Windows.Services;

/// <summary>Les services de Windows : démarrage automatique, installation et retrait.</summary>
public static unsafe partial class WindowsServices
{
    public const uint StartAutomatic = 2;

    private const uint NoChange = 0xFFFFFFFF;
    private const uint OwnProcess = 0x10;
    private const uint AllAccess = 0xF01FF;
    private const uint ChangeConfig = 0x2;
    private const uint QueryStatus = 0x4;
    private const uint Start = 0x10;
    private const uint Stop = 0x20;
    private const uint DeleteAccess = 0x10000;
    private const int AccessDenied = 5;
    private const int AlreadyRunning = 1056;
    private const int NotRunning = 1062;
    private const int DoesNotExist = 1060;

    public static uint GetStart(string name)
    {
        using RegistryKey key = OpenSettings(name, writable: false);
        return (uint)(int)key.GetValue("Start")!;
    }

    public static void SetStart(string name, uint start)
    {
        using Handle service = Open(name, ChangeConfig);
        if (ChangeServiceConfig(service.Value, NoChange, start, NoChange, null, null, 0, null, null, null, null))
        {
            return;
        }

        int error = Marshal.GetLastPInvokeError();
        if (error != AccessDenied)
        {
            throw WindowsError.Create(error, $"Réglage du service {name}");
        }

        // Windows protège certains de ses services pendant qu'ils tournent. Écrit ici, le réglage vaut au prochain démarrage.
        using RegistryKey key = OpenSettings(name, writable: true);
        key.SetValue("Start", (int)start, RegistryValueKind.DWord);
    }

    /// <summary>Fait démarrer un service avec Windows, en notant son réglage d'avant.</summary>
    public static void MakeAutomatic(string name, ChangeJournal journal)
    {
        uint current = GetStart(name);
        if (current != StartAutomatic)
        {
            journal.Record(new SystemChange
            {
                Kind = ChangeKind.ServiceStart,
                Target = name,
                Previous = current.ToString(CultureInfo.InvariantCulture),
            });
            SetStart(name, StartAutomatic);
        }

        Run(name);
    }

    public static void Run(string name)
    {
        using Handle service = Open(name, Start);
        if (!StartService(service.Value, 0, 0) && Marshal.GetLastPInvokeError() is int error and not AlreadyRunning)
        {
            throw WindowsError.Create(error, $"Démarrage du service {name}");
        }
    }

    public static bool Exists(string name)
    {
        using Handle manager = OpenManager(1);
        using Handle service = new(OpenService(manager.Value, name, QueryStatus));
        return service.Value != 0;
    }

    public static bool IsRunning(string name)
    {
        using Handle service = Open(name, QueryStatus);
        return QueryServiceStatus(service.Value, out Status status) && status.CurrentState == 4;
    }

    /// <summary>Crée le service ou met à jour son fichier, puis demande à Windows de le relancer après une panne.</summary>
    /// <param name="dependency">Le service de Windows qui doit démarrer avant.</param>
    public static void Install(string name, string displayName, string description, string command, string dependency)
    {
        string dependencies = dependency + '\0'; // Une liste, qui finit par deux zéros.
        using Handle manager = OpenManager(2 | 1);
        nint created = CreateService(manager.Value, name, displayName, AllAccess, OwnProcess, StartAutomatic, 1, command, null, 0, dependencies, null, null);
        using Handle service = created != 0 ? new Handle(created) : Open(name, AllAccess);
        WindowsError.ThrowIfFalse(
            ChangeServiceConfig(service.Value, NoChange, StartAutomatic, NoChange, command, null, 0, dependencies, null, null, displayName),
            $"Installation du service {name}");

        fixed (char* text = description)
        {
            char* value = text;
            ChangeServiceConfig2(service.Value, 1, &value);
        }

        FailureAction* actions = stackalloc FailureAction[3];
        actions[0] = actions[1] = actions[2] = new FailureAction { Type = 1, Delay = 2000 };
        FailureActions failure = new() { ResetPeriod = 3600, Count = 3, Actions = actions };
        ChangeServiceConfig2(service.Value, 2, &failure);

        // Relancer aussi un service qui s'arrête en signalant une erreur, pas seulement celui qui plante.
        int isErrorEnough = 1;
        ChangeServiceConfig2(service.Value, 4, &isErrorEnough);
    }

    public static void StopAndWait(string name, TimeSpan timeout)
    {
        using Handle service = Open(name, Stop | QueryStatus);
        if (!ControlService(service.Value, 1, out _) && Marshal.GetLastPInvokeError() is int error and not NotRunning)
        {
            throw WindowsError.Create(error, $"Arrêt du service {name}");
        }

        long limit = Environment.TickCount64 + (long)timeout.TotalMilliseconds;
        while (QueryServiceStatus(service.Value, out Status status) && status.CurrentState != 1)
        {
            if (Environment.TickCount64 > limit)
            {
                throw new TimeoutException($"Le service {name} ne s'arrête pas.");
            }

            Thread.Sleep(200);
        }
    }

    public static void Remove(string name)
    {
        using Handle manager = OpenManager(1);
        using Handle service = new(OpenService(manager.Value, name, DeleteAccess));
        if (service.Value == 0)
        {
            int error = Marshal.GetLastPInvokeError();
            if (error == DoesNotExist)
            {
                return;
            }

            throw WindowsError.Create(error, $"Retrait du service {name}");
        }

        WindowsError.ThrowIfFalse(DeleteService(service.Value), $"Retrait du service {name}");
    }

    private static RegistryKey OpenSettings(string name, bool writable) =>
        Microsoft.Win32.Registry.LocalMachine.OpenSubKey($@"SYSTEM\CurrentControlSet\Services\{name}", writable)
            ?? throw new InvalidOperationException($"Le service {name} n'existe pas.");

    private static Handle OpenManager(uint access)
    {
        nint manager = OpenSCManager(null, null, access);
        WindowsError.ThrowIfFalse(manager != 0, "Accès aux services de Windows");
        return new Handle(manager);
    }

    private static Handle Open(string name, uint access)
    {
        using Handle manager = OpenManager(1);
        nint service = OpenService(manager.Value, name, access);
        WindowsError.ThrowIfFalse(service != 0, $"Accès au service {name}");
        return new Handle(service);
    }

    private readonly struct Handle(nint value) : IDisposable
    {
        public nint Value { get; } = value;

        public void Dispose()
        {
            if (Value != 0)
            {
                CloseServiceHandle(Value);
            }
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Status
    {
        public uint ServiceType;
        public uint CurrentState;
        public uint ControlsAccepted;
        public uint ExitCode;
        public uint ServiceExitCode;
        public uint CheckPoint;
        public uint WaitHint;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct FailureAction
    {
        public int Type;
        public uint Delay;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct FailureActions
    {
        public uint ResetPeriod;
        public char* RebootMessage;
        public char* Command;
        public uint Count;
        public FailureAction* Actions;
    }

    private const string Library = "advapi32.dll";

    [LibraryImport(Library, EntryPoint = "OpenSCManagerW", SetLastError = true, StringMarshalling = StringMarshalling.Utf16)]
    private static partial nint OpenSCManager(string? machine, string? database, uint access);

    [LibraryImport(Library, EntryPoint = "OpenServiceW", SetLastError = true, StringMarshalling = StringMarshalling.Utf16)]
    private static partial nint OpenService(nint manager, string name, uint access);

    [LibraryImport(Library, EntryPoint = "CreateServiceW", SetLastError = true, StringMarshalling = StringMarshalling.Utf16)]
    private static partial nint CreateService(nint manager, string name, string displayName, uint access, uint type, uint start, uint errorControl, string path, string? group, nint tag, string? dependencies, string? account, string? password);

    [LibraryImport(Library, EntryPoint = "ChangeServiceConfigW", SetLastError = true, StringMarshalling = StringMarshalling.Utf16)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool ChangeServiceConfig(nint service, uint type, uint start, uint errorControl, string? path, string? group, nint tag, string? dependencies, string? account, string? password, string? displayName);

    [LibraryImport(Library, EntryPoint = "ChangeServiceConfig2W", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool ChangeServiceConfig2(nint service, uint level, void* info);

    [LibraryImport(Library, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool QueryServiceStatus(nint service, out Status status);

    [LibraryImport(Library, EntryPoint = "StartServiceW", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool StartService(nint service, uint count, nint arguments);

    [LibraryImport(Library, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool ControlService(nint service, uint control, out Status status);

    [LibraryImport(Library, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool DeleteService(nint service);

    [LibraryImport(Library)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool CloseServiceHandle(nint handle);
}
