using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace Preau.Windows.Sessions;

/// <summary>Lance un programme avec les droits d'un autre compte.</summary>
internal static unsafe partial class UserProcess
{
    public enum Desktop
    {
        /// <summary>À l'écran de la session.</summary>
        Visible,

        /// <summary>Créé puis refermé avant d'avoir rien exécuté : dit seulement si Windows l'autorise.</summary>
        Probe,
    }

    public readonly record struct Result(int Id, int Error);

    private const uint UnicodeEnvironment = 0x400;
    private const uint Suspended = 0x4;
    private const uint NoWindow = 0x08000000;

    public static Result Start(SafeAccessTokenHandle token, string program, string arguments, Desktop desktop)
    {
        Result result = TryStart(token, program, arguments, desktop);
        return result.Error == 0 ? result : throw WindowsError.Create(result.Error, $"Ouverture de {Path.GetFileName(program)}");
    }

    public static Result TryStart(SafeAccessTokenHandle token, string program, string arguments, Desktop desktop)
    {
        WindowsError.ThrowIfFalse(DuplicateTokenEx(token, 0x02000000, 0, 2, 1, out SafeAccessTokenHandle primary), "Préparation de la session");
        using (primary)
        {
            if (desktop == Desktop.Probe)
            {
                // La Loupe et le clavier visuel exigent ce droit. Sans lui, Windows répond « élévation requise »
                // avant même de regarder le filtre.
                const int uiAccess = 26;
                uint enabled = 1;
                WindowsError.ThrowIfFalse(SetTokenInformation(primary, uiAccess, &enabled, sizeof(uint)), "Préparation de la vérification");
            }

            CreateEnvironmentBlock(out nint environment, primary, false);
            try
            {
                string command = $"\"{program}\" {arguments}".TrimEnd() + "\0";
                bool probe = desktop == Desktop.Probe;
                char[] line = command.ToCharArray(); // Windows modifie ce texte pendant l'appel.
                fixed (char* linePointer = line, desktopName = probe ? null : @"winsta0\default")
                {
                    StartupInfo startup = new() { Size = (uint)sizeof(StartupInfo), Desktop = desktopName };
                    if (!CreateProcessAsUser(
                        primary, program, linePointer, 0, 0, false,
                        UnicodeEnvironment | (probe ? Suspended | NoWindow : 0),
                        environment, Path.GetDirectoryName(program), &startup, out ProcessInfo process))
                    {
                        return new Result(0, Marshal.GetLastPInvokeError());
                    }

                    if (probe)
                    {
                        TerminateProcess(process.Process, 0);
                    }

                    CloseHandle(process.Thread);
                    CloseHandle(process.Process);
                    return new Result((int)process.ProcessId, 0);
                }
            }
            finally
            {
                if (environment != 0)
                {
                    DestroyEnvironmentBlock(environment);
                }
            }
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct StartupInfo
    {
        public uint Size;
        public char* Reserved;
        public char* Desktop;
        public char* Title;
        public uint X;
        public uint Y;
        public uint Width;
        public uint Height;
        public uint WidthChars;
        public uint HeightChars;
        public uint Fill;
        public uint Flags;
        public ushort Show;
        public ushort ReservedSize;
        public nint ReservedData;
        public nint Input;
        public nint Output;
        public nint Error;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct ProcessInfo
    {
        public nint Process;
        public nint Thread;
        public uint ProcessId;
        public uint ThreadId;
    }

    [LibraryImport("advapi32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool DuplicateTokenEx(SafeAccessTokenHandle token, uint access, nint attributes, int level, int type, out SafeAccessTokenHandle copy);

    [LibraryImport("advapi32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool SetTokenInformation(SafeAccessTokenHandle token, int kind, void* value, uint size);

    [LibraryImport("advapi32.dll", EntryPoint = "CreateProcessAsUserW", SetLastError = true, StringMarshalling = StringMarshalling.Utf16)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool CreateProcessAsUser(
        SafeAccessTokenHandle token, string program, char* command, nint processAttributes, nint threadAttributes,
        [MarshalAs(UnmanagedType.Bool)] bool inherit, uint flags, nint environment, string? folder, StartupInfo* startup, out ProcessInfo process);

    [LibraryImport("userenv.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool CreateEnvironmentBlock(out nint environment, SafeAccessTokenHandle token, [MarshalAs(UnmanagedType.Bool)] bool inherit);

    [LibraryImport("userenv.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool DestroyEnvironmentBlock(nint environment);

    [LibraryImport("kernel32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool TerminateProcess(nint process, uint code);

    [LibraryImport("kernel32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool CloseHandle(nint handle);
}
