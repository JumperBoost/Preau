using System.Runtime.InteropServices;
using System.Security.Claims;
using System.Security.Principal;
using Microsoft.Win32.SafeHandles;

namespace Preau.Windows.Sessions;

/// <param name="LogonTime">Avec le numéro, désigne une ouverture de session et une seule.</param>
public sealed record UserSession(uint Id, string Sid, bool IsInFront, long LogonTime, bool IsAdministrator);

/// <summary>Les sessions Windows ouvertes. Demande les droits du service (LocalSystem).</summary>
public static unsafe partial class WindowsSessions
{
    private const int Active = 0;
    private const uint CurrentSession = 0xFFFFFFFF;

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
                    sessions.Add(new UserSession(
                        infos[i].Id, identity.User!.Value, infos[i].State == Active, ReadLogonTime(infos[i].Id), IsAdministrator(identity)));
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

    /// <summary>
    /// Quitte l'écran de la session en cours sans la fermer : Windows montre alors l'écran de connexion
    /// et tous les comptes. N'importe quel compte peut le faire pour lui-même.
    /// </summary>
    public static void ShowSignIn() => WindowsError.ThrowIfFalse(WTSDisconnectSession(0, CurrentSession, false), "Passage à l'écran de connexion");

    /// <summary>Ouvre un programme à l'écran, dans la session de l'élève et avec ses droits.</summary>
    public static int Launch(uint session, string program, string arguments)
    {
        WindowsError.ThrowIfFalse(WTSQueryUserToken(session, out nint raw), "Accès à la session");
        using SafeAccessTokenHandle token = new(raw);
        return UserProcess.Start(token, program, arguments, UserProcess.Desktop.Visible).Id;
    }

    /// <summary>Vrai aussi quand Windows n'a pas encore donné ces droits aux programmes de la session.</summary>
    private static bool IsAdministrator(WindowsIdentity identity) => identity.Claims.Any(c =>
        c.Type is ClaimTypes.GroupSid or ClaimTypes.DenyOnlySid && c.Value == "S-1-5-32-544");

    private static long ReadLogonTime(uint session)
    {
        const int sessionInfo = 24;
        const int logonTimeOffset = 200; // Place de LogonTime dans la structure WTSINFOW.
        if (!WTSQuerySessionInformation(0, session, sessionInfo, out byte* data, out uint size))
        {
            return 0;
        }

        try
        {
            return size >= logonTimeOffset + sizeof(long) ? *(long*)(data + logonTimeOffset) : 0;
        }
        finally
        {
            WTSFreeMemory(data);
        }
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

    [LibraryImport("wtsapi32.dll", EntryPoint = "WTSQuerySessionInformationW", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool WTSQuerySessionInformation(nint server, uint session, int info, out byte* data, out uint size);

    [LibraryImport("wtsapi32.dll")]
    private static partial void WTSFreeMemory(void* memory);

    [LibraryImport("wtsapi32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool WTSQueryUserToken(uint session, out nint token);

    [LibraryImport("wtsapi32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool WTSLogoffSession(nint server, uint session, [MarshalAs(UnmanagedType.Bool)] bool wait);

    [LibraryImport("wtsapi32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool WTSDisconnectSession(nint server, uint session, [MarshalAs(UnmanagedType.Bool)] bool wait);
}
