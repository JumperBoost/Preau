using System.Runtime.InteropServices;
using System.Security.Principal;
using Microsoft.Win32.SafeHandles;

namespace Preau.Windows.Sessions;

public sealed record UserSession(uint Id, string Sid, bool IsInFront);

/// <summary>Les sessions Windows ouvertes. Demande les droits du service (LocalSystem).</summary>
public static unsafe partial class WindowsSessions
{
    private const int Active = 0;

    public static IReadOnlyList<UserSession> List()
    {
        WindowsError.ThrowIfFalse(WTSEnumerateSessions(0, 0, 1, out SessionInfo* infos, out int count), "Lecture des sessions");
        try
        {
            List<UserSession> sessions = [];
            for (int i = 0; i < count; i++)
            {
                // Une session peut se fermer pendant la lecture : elle n'a alors plus de jeton.
                if (infos[i].Id != 0 && WTSQueryUserToken(infos[i].Id, out nint raw))
                {
                    using SafeAccessTokenHandle token = new(raw);
                    using WindowsIdentity identity = new(token.DangerousGetHandle());
                    sessions.Add(new UserSession(infos[i].Id, identity.User!.Value, infos[i].State == Active));
                }
            }

            return sessions;
        }
        finally
        {
            WTSFreeMemory(infos);
        }
    }

    public static UserSession? Find(string sid) => List().FirstOrDefault(s => s.Sid == sid);

    public static void LogOff(uint session) => WTSLogoffSession(0, session, false);

    public static void LogOffAndWait(string sid, TimeSpan timeout)
    {
        long limit = Environment.TickCount64 + (long)timeout.TotalMilliseconds;
        while (Find(sid) is { } session)
        {
            if (Environment.TickCount64 > limit)
            {
                throw new TimeoutException("La session de contrôle ne se ferme pas.");
            }

            LogOff(session.Id);
            Thread.Sleep(1000);
        }
    }

    /// <summary>Ouvre un programme à l'écran, dans la session de l'élève et avec ses droits.</summary>
    public static int Launch(uint session, string program, string arguments)
    {
        WindowsError.ThrowIfFalse(WTSQueryUserToken(session, out nint raw), "Accès à la session");
        using SafeAccessTokenHandle token = new(raw);
        return UserProcess.Start(token, program, arguments, UserProcess.Desktop.Visible).Id;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct SessionInfo
    {
        public uint Id;
        public char* Name;
        public int State;
    }

    [LibraryImport("wtsapi32.dll", EntryPoint = "WTSEnumerateSessionsW", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool WTSEnumerateSessions(nint server, uint reserved, uint version, out SessionInfo* infos, out int count);

    [LibraryImport("wtsapi32.dll")]
    private static partial void WTSFreeMemory(void* memory);

    [LibraryImport("wtsapi32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool WTSQueryUserToken(uint session, out nint token);

    [LibraryImport("wtsapi32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool WTSLogoffSession(nint server, uint session, [MarshalAs(UnmanagedType.Bool)] bool wait);
}
