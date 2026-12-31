using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Security.Principal;
using Preau.Core.Changes;
using Preau.Core.Sessions;
using Preau.Windows.Sessions;

namespace Preau.Windows.Accounts;

/// <summary>Le compte de contrôle : un compte standard, local, sans mot de passe.</summary>
public static unsafe partial class ExamAccount
{
    private const uint AlreadyExists = 2224;
    private const uint NotFound = 2221;
    private const uint AlreadyMember = 1378;
    private const int ProfileExists = unchecked((int)0x800700B7);

    // Script | mot de passe facultatif | non modifiable | compte normal | sans expiration.
    private const uint Flags = 0x1 | 0x20 | 0x40 | 0x200 | 0x10000;

    public static bool Exists(string name) => FindSid(name) is not null;

    public static string? FindSid(string name)
    {
        try
        {
            NTAccount account = new(Environment.MachineName, name);
            return ((SecurityIdentifier)account.Translate(typeof(SecurityIdentifier))).Value;
        }
        catch (IdentityNotMappedException)
        {
            return null;
        }
    }

    public static string? FindName(string sid)
    {
        try
        {
            string full = new SecurityIdentifier(sid).Translate(typeof(NTAccount)).Value;
            return full[(full.IndexOf('\\', StringComparison.Ordinal) + 1)..];
        }
        catch (IdentityNotMappedException)
        {
            return null;
        }
    }

    /// <summary>Le compte n'existe plus, par exemple parce que quelqu'un l'a supprimé dans les Paramètres de Windows.</summary>
    public static bool IsGone(Installation installation) =>
        FindName(installation.AccountSid) is null && FindSid(installation.AccountName) != installation.AccountSid;

    /// <summary>Crée le compte et son dossier. Refuse de reprendre un compte existant : il pourrait être à quelqu'un.</summary>
    /// <returns>Le SID du compte.</returns>
    public static string Create(string name, string comment, ChangeJournal journal, string? password = null)
    {
        fixed (char* namePointer = name, commentPointer = comment, passwordPointer = password)
        {
            UserInfo user = new() { Name = namePointer, Password = passwordPointer, Privilege = 1, Comment = commentPointer, Flags = Flags };
            uint error = NetUserAdd(null, 1, &user, out _);
            if (error == AlreadyExists)
            {
                throw new InvalidOperationException($"Un compte « {name} » existe déjà sur ce PC.");
            }

            ThrowIfNetError(error, $"Création du compte {name}");
        }

        string sid = FindSid(name) ?? throw new InvalidOperationException($"Le compte {name} vient d'être créé mais reste introuvable.");
        journal.Record(new SystemChange { Kind = ChangeKind.Account, Target = sid, Name = name });
        AddToUsers(sid);
        CreateProfileFolder(sid, name);
        return sid;
    }

    /// <param name="password">Vide ou null : le compte s'ouvre sans mot de passe.</param>
    public static void SetPassword(string name, string? password)
    {
        const uint passwordLevel = 1003;
        fixed (char* pointer = password ?? "")
        {
            char* value = pointer;
            ThrowIfNetError(NetUserSetInfo(null, name, passwordLevel, &value, out _), "Changement du mot de passe");
        }
    }

    /// <summary>Ferme la session du compte, puis efface son dossier et le compte lui-même.</summary>
    public static void Delete(string sid)
    {
        WindowsSessions.LogOffAndWait(sid, TimeSpan.FromSeconds(60));
        string? name = FindName(sid);

        // Le dossier d'abord : sans le compte, Windows ne sait plus à qui il appartient.
        if (FindProfile(sid) is not null)
        {
            Retry(() => DeleteProfile(sid, null, null), "Suppression du dossier du compte de contrôle");
        }

        if (name is not null)
        {
            uint error = NetUserDel(null, name);
            if (error != NotFound)
            {
                ThrowIfNetError(error, $"Suppression du compte {name}");
            }
        }
    }

    /// <summary>Le dossier du compte, par exemple C:\Users\Examen.</summary>
    public static string? FindProfile(string sid)
    {
        using Microsoft.Win32.RegistryKey? key = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(
            $@"SOFTWARE\Microsoft\Windows NT\CurrentVersion\ProfileList\{sid}");
        return key?.GetValue("ProfileImagePath") as string;
    }

    private static void AddToUsers(string sid)
    {
        string group = new SecurityIdentifier(WellKnownSidType.BuiltinUsersSid, null).Translate(typeof(NTAccount)).Value;
        group = group[(group.IndexOf('\\', StringComparison.Ordinal) + 1)..];
        SecurityIdentifier member = new(sid);
        byte[] binary = new byte[member.BinaryLength];
        member.GetBinaryForm(binary, 0);
        fixed (byte* pointer = binary)
        {
            byte* entry = pointer;
            uint error = NetLocalGroupAddMembers(null, group, 0, &entry, 1);
            if (error != AlreadyMember)
            {
                ThrowIfNetError(error, $"Ajout au groupe {group}");
            }
        }
    }

    private static void CreateProfileFolder(string sid, string name)
    {
        char* path = stackalloc char[260];
        int result = CreateProfile(sid, name, path, 260);
        if (result is not 0 and not ProfileExists)
        {
            Marshal.ThrowExceptionForHR(result);
        }
    }

    private static void Retry(Func<bool> action, string description)
    {
        for (int attempt = 1; !action(); attempt++)
        {
            int error = Marshal.GetLastPInvokeError();
            if (attempt == 20)
            {
                throw WindowsError.Create(error, description);
            }

            Thread.Sleep(500); // Windows libère le dossier quelques secondes après la fermeture de session.
        }
    }

    private static void ThrowIfNetError(uint error, string action)
    {
        if (error >= 2100)
        {
            throw new Win32Exception((int)error, $"{action} : erreur {error} des comptes Windows.");
        }

        WindowsError.ThrowIfError(error, action);
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct UserInfo
    {
        public char* Name;
        public char* Password;
        public uint PasswordAge;
        public uint Privilege;
        public char* HomeFolder;
        public char* Comment;
        public uint Flags;
        public char* ScriptPath;
    }

    [LibraryImport("netapi32.dll", StringMarshalling = StringMarshalling.Utf16)]
    private static partial uint NetUserAdd(string? server, uint level, UserInfo* user, out uint badParameter);

    [LibraryImport("netapi32.dll", StringMarshalling = StringMarshalling.Utf16)]
    private static partial uint NetUserSetInfo(string? server, string name, uint level, void* buffer, out uint badParameter);

    [LibraryImport("netapi32.dll", StringMarshalling = StringMarshalling.Utf16)]
    private static partial uint NetUserDel(string? server, string name);

    [LibraryImport("netapi32.dll", StringMarshalling = StringMarshalling.Utf16)]
    private static partial uint NetLocalGroupAddMembers(string? server, string group, uint level, byte** members, uint count);

    [LibraryImport("userenv.dll", StringMarshalling = StringMarshalling.Utf16)]
    private static partial int CreateProfile(string sid, string name, char* path, uint length);

    [LibraryImport("userenv.dll", EntryPoint = "DeleteProfileW", SetLastError = true, StringMarshalling = StringMarshalling.Utf16)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool DeleteProfile(string sid, string? path, string? computer);
}
