using System.Runtime.InteropServices;

namespace Preau.Windows.Accounts;

/// <summary>Le compte Windows d'une personne qui utilise ce PC.</summary>
public sealed record WindowsAccount(string Sid, string Name, bool IsAdministrator);

/// <summary>Les comptes de ce PC, sans ceux que Windows garde pour lui.</summary>
public static unsafe partial class WindowsAccounts
{
    private const uint NormalAccounts = 2;
    private const uint Disabled = 0x2;
    private const uint Administrator = 2;
    private const uint FirstPersonalId = 1000; // En dessous : Administrateur, Invité et les comptes techniques.

    /// <param name="examSid">Le compte de contrôle, à laisser de côté.</param>
    public static IReadOnlyList<WindowsAccount> List(string? examSid)
    {
        const uint noLimit = uint.MaxValue;
        List<WindowsAccount> accounts = [];
        uint error = NetUserEnum(null, 3, NormalAccounts, out AccountInfo* list, noLimit, out uint count, out _, 0);
        try
        {
            WindowsError.ThrowIfError(error, "Lecture des comptes de Windows");
            for (uint i = 0; i < count; i++)
            {
                AccountInfo account = list[i];
                string name = new(account.Name);
                if ((account.Flags & Disabled) == 0 && account.Id >= FirstPersonalId && ExamAccount.FindSid(name) is { } sid && sid != examSid)
                {
                    // Un compte Microsoft porte un nom court. Windows montre alors le nom complet.
                    string full = account.FullName is null ? "" : new(account.FullName);
                    accounts.Add(new WindowsAccount(sid, full.Length > 0 ? full : name, account.Privilege == Administrator));
                }
            }
        }
        finally
        {
            _ = NetApiBufferFree(list);
        }

        return accounts;
    }

    /// <summary>Le compte de l'élève quand il n'y a pas à hésiter : le seul compte standard, ou le seul compte.</summary>
    public static string? FindOnlyStudent(string? examSid)
    {
        IReadOnlyList<WindowsAccount> accounts = List(examSid);
        WindowsAccount[] standard = [.. accounts.Where(a => !a.IsAdministrator)];
        return standard.Length == 1 ? standard[0].Sid : accounts.Count == 1 ? accounts[0].Sid : null;
    }

    /// <summary>USER_INFO_3.</summary>
    [StructLayout(LayoutKind.Sequential)]
    private struct AccountInfo
    {
        public char* Name;
        public char* Password;
        public uint PasswordAge;
        public uint Privilege;
        public char* HomeFolder;
        public char* Comment;
        public uint Flags;
        public char* ScriptPath;
        public uint AuthenticationFlags;
        public char* FullName;
        public char* UserComment;
        public char* Parameters;
        public char* Workstations;
        public uint LastLogon;
        public uint LastLogoff;
        public uint Expires;
        public uint MaximumStorage;
        public uint UnitsPerWeek;
        public byte* LogonHours;
        public uint BadPasswords;
        public uint Logons;
        public char* LogonServer;
        public uint CountryCode;
        public uint CodePage;
        public uint Id;
        public uint PrimaryGroup;
        public char* Profile;
        public char* HomeDrive;
        public uint IsPasswordExpired;
    }

    [LibraryImport("netapi32.dll", StringMarshalling = StringMarshalling.Utf16)]
    private static partial uint NetUserEnum(
        string? server, uint level, uint filter, out AccountInfo* list, uint maximum, out uint read, out uint total, nint resume);

    [LibraryImport("netapi32.dll")]
    private static partial uint NetApiBufferFree(void* buffer);
}
