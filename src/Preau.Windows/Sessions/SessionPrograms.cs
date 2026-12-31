using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Security.Principal;
using Preau.Core.Locking;

namespace Preau.Windows.Sessions;

/// <summary>Les programmes ouverts dans une session.</summary>
internal static unsafe partial class SessionPrograms
{
    public static bool IsRunning(uint session, string program) => List(session).Any(p => p.Path.Equals(program, StringComparison.OrdinalIgnoreCase));

    /// <summary>Ne touche qu'aux programmes du compte : dans sa session, Windows et les pilotes ont aussi les leurs.</summary>
    /// <returns>Les noms des programmes fermés que l'élève a pu ouvrir.</returns>
    public static IReadOnlyList<string> CloseForbidden(uint session, string accountSid, ProgramRules rules, IReadOnlyList<int> withWindow)
    {
        List<string> closed = [];
        foreach ((int id, string path) in List(session))
        {
            if ((withWindow.Contains(id) ? rules.CanShowWindow(path) : rules.IsAllowed(path)) || ReadOwner(id) != accountSid)
            {
                continue;
            }

            try
            {
                using Process process = Process.GetProcessById(id);
                process.Kill();
                if (!rules.IsPartOfAllowed(path))
                {
                    closed.Add(Path.GetFileNameWithoutExtension(path));
                }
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

    private static string? ReadOwner(int id)
    {
        nint handle = OpenProcess(0x1000, false, (uint)id);
        if (handle == 0)
        {
            return null;
        }

        bool opened = OpenProcessToken(handle, 0x8, out nint token);
        CloseHandle(handle);
        if (!opened)
        {
            return null;
        }

        try
        {
            using WindowsIdentity owner = new(token);
            return owner.User?.Value;
        }
        finally
        {
            CloseHandle(token);
        }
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

    [LibraryImport("advapi32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool OpenProcessToken(nint process, uint access, out nint token);

    [LibraryImport("kernel32.dll", EntryPoint = "QueryFullProcessImageNameW")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool QueryFullProcessImageName(nint process, uint flags, char* name, ref uint size);

    [LibraryImport("kernel32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool CloseHandle(nint handle);
}
