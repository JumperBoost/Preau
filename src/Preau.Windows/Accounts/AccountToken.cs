using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32.SafeHandles;

namespace Preau.Windows.Accounts;

/// <summary>
/// Les droits d'un compte local, sans son mot de passe (ouverture « S4U », celle du planificateur de tâches).
/// Réservé au service : Windows la refuse à un simple administrateur.
/// </summary>
internal static unsafe partial class AccountToken
{
    public static SafeAccessTokenHandle Open(string name)
    {
        byte[] process = Encoding.ASCII.GetBytes("Preau");
        byte[] package = Encoding.ASCII.GetBytes("MICROSOFT_AUTHENTICATION_PACKAGE_V1_0");
        string machine = Environment.MachineName;
        fixed (byte* processPointer = process, packagePointer = package)
        {
            AnsiText processName = new(processPointer, process.Length);
            Check(LsaRegisterLogonProcess(&processName, out nint lsa, out _), "Vérification des droits du compte");
            try
            {
                AnsiText packageName = new(packagePointer, package.Length);
                Check(LsaLookupAuthenticationPackage(lsa, &packageName, out uint packageId), "Vérification des droits du compte");

                // La demande et ses textes doivent tenir dans un seul bloc.
                int nameSize = name.Length * 2;
                int machineSize = machine.Length * 2;
                int size = sizeof(LogonRequest) + nameSize + machineSize;
                byte* buffer = stackalloc byte[size];
                char* nameStart = (char*)(buffer + sizeof(LogonRequest));
                char* machineStart = nameStart + name.Length;
                name.AsSpan().CopyTo(new Span<char>(nameStart, name.Length));
                machine.AsSpan().CopyTo(new Span<char>(machineStart, machine.Length));
                *(LogonRequest*)buffer = new LogonRequest
                {
                    MessageType = 12,
                    User = new WideText(nameStart, nameSize),
                    Domain = new WideText(machineStart, machineSize),
                };

                TokenSource source = default;
                "Preau"u8.CopyTo(new Span<byte>(source.Name, 8));
                int status = LsaLogonUser(
                    lsa, &processName, 3, packageId, buffer, (uint)size, 0, &source,
                    out nint profile, out _, out _, out SafeAccessTokenHandle token, out _, out _);
                Check(status, $"Ouverture des droits du compte {name}");
                if (profile != 0)
                {
                    _ = LsaFreeReturnBuffer(profile);
                }

                return token;
            }
            finally
            {
                _ = LsaDeregisterLogonProcess(lsa);
            }
        }
    }

    private static void Check(int status, string action)
    {
        if (status < 0)
        {
            throw WindowsError.Create((int)LsaNtStatusToWinError(status), action);
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private readonly struct AnsiText(byte* text, int length)
    {
        public readonly ushort Length = (ushort)length;
        public readonly ushort Maximum = (ushort)length;
        public readonly byte* Text = text;
    }

    [StructLayout(LayoutKind.Sequential)]
    private readonly struct WideText(char* text, int size)
    {
        public readonly ushort Length = (ushort)size;
        public readonly ushort Maximum = (ushort)size;
        public readonly char* Text = text;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct LogonRequest
    {
        public int MessageType;
        public uint Flags;
        public WideText User;
        public WideText Domain;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct TokenSource
    {
        public fixed byte Name[8];
        public long Id;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Quota
    {
        public nuint PagedPool;
        public nuint NonPagedPool;
        public nuint MinimumWorkingSet;
        public nuint MaximumWorkingSet;
        public nuint Pagefile;
        public long TimeLimit;
    }

    [LibraryImport("secur32.dll")]
    private static partial int LsaRegisterLogonProcess(AnsiText* name, out nint lsa, out uint mode);

    [LibraryImport("secur32.dll")]
    private static partial int LsaLookupAuthenticationPackage(nint lsa, AnsiText* name, out uint package);

    [LibraryImport("secur32.dll")]
    private static partial int LsaLogonUser(
        nint lsa, AnsiText* origin, int logonType, uint package, void* request, uint requestSize, nint groups, TokenSource* source,
        out nint profile, out uint profileSize, out long logonId, out SafeAccessTokenHandle token, out Quota quota, out int subStatus);

    [LibraryImport("secur32.dll")]
    private static partial int LsaFreeReturnBuffer(nint buffer);

    [LibraryImport("secur32.dll")]
    private static partial int LsaDeregisterLogonProcess(nint lsa);

    [LibraryImport("advapi32.dll")]
    private static partial uint LsaNtStatusToWinError(int status);
}
