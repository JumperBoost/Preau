using System.Diagnostics;
using System.Runtime.InteropServices;
using Preau.Core.Locking;

namespace Preau.Windows.Sessions;

/// <summary>Les programmes ouverts dans une session.</summary>
internal static unsafe partial class SessionPrograms
{
    public static bool IsRunning(uint session, string program) => List(session).Any(p => p.Path.Equals(program, StringComparison.OrdinalIgnoreCase));

    /// <returns>Le nom du dernier programme fermé, ou null.</returns>
    public static string? CloseForbidden(uint session, ProgramRules rules)
    {
        string? closed = null;
        foreach ((int id, string path) in List(session))
        {
            if (rules.IsAllowed(path))
            {
                continue;
            }

            try
            {
                using Process process = Process.GetProcessById(id);
                process.Kill();
                closed = Path.GetFileNameWithoutExtension(path);
            }
            catch (Exception e) when (e is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception)
            {
                // Déjà fermé, ou protégé par Windows : on réessaie au prochain passage.
            }
        }

        return closed;
    }

    private static List<(int Id, string Path)> List(uint session)
    {
        List<(int, string)> programs = [];
        foreach (Process process in Process.GetProcesses())
        {
            using (process)
            {
                if (process.Id != 0 && ProcessIdToSessionId((uint)process.Id, out uint owner) && owner == session && ReadPath(process.Id) is { } path)
                {
                    programs.Add((process.Id, path));
                }
            }
        }

        return programs;
    }

    private static string? ReadPath(int id)
    {
        nint handle = OpenProcess(0x1000, false, (uint)id);
        if (handle == 0)
        {
            return null;
        }

        char* buffer = stackalloc char[1024];
        uint length = 1024;
        bool read = QueryFullProcessImageName(handle, 0, buffer, ref length);
        CloseHandle(handle);
        return read ? new string(buffer, 0, (int)length) : null;
    }

    [LibraryImport("kernel32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool ProcessIdToSessionId(uint process, out uint session);

    [LibraryImport("kernel32.dll")]
    private static partial nint OpenProcess(uint access, [MarshalAs(UnmanagedType.Bool)] bool inherit, uint id);

    [LibraryImport("kernel32.dll", EntryPoint = "QueryFullProcessImageNameW")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool QueryFullProcessImageName(nint process, uint flags, char* name, ref uint size);

    [LibraryImport("kernel32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool CloseHandle(nint handle);
}
