using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;

namespace Preau.App;

/// <summary>Le navigateur habituel de ce compte.</summary>
internal static partial class Browser
{
    /// <summary>Par Windows, la fin de l'adresse d'un fichier serait oubliée. Le navigateur la reçoit donc directement.</summary>
    public static void Open(string address)
    {
        try
        {
            // Sinon, un Edge jamais ouvert montre son accueil à la place. L'option vient après l'adresse : Firefox saute ce qui suit une option inconnue.
            Process.Start(new ProcessStartInfo(Find(), $"\"{address}\" --no-first-run"))?.Dispose();
        }
        catch (Exception e) when (e is Win32Exception or InvalidOperationException)
        {
            // Un navigateur qui ne se laisse pas lancer ainsi. Windows sait l'ouvrir, à la première page de l'aide.
            Process.Start(new ProcessStartInfo(address) { UseShellExecute = true })?.Dispose();
        }
    }

    /// <summary>Windows laisse une fenêtre passer devant si celle où l'on vient de cliquer le permet.</summary>
    public static void LetItComeForward()
    {
        const int anyProcess = -1;
        AllowSetForegroundWindow(anyProcess);
    }

    /// <returns>Vide si Windows ne le dit pas.</returns>
    private static string Find()
    {
        const int executable = 2;
        char[] path = new char[1024];
        int length = path.Length;
        return AssocQueryString(0, executable, "https", "open", path, ref length) == 0 ? new string(path, 0, length - 1) : "";
    }

    [LibraryImport("shlwapi.dll", EntryPoint = "AssocQueryStringW", StringMarshalling = StringMarshalling.Utf16)]
    private static partial int AssocQueryString(int flags, int wanted, string association, string verb, [Out] char[] text, ref int length);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool AllowSetForegroundWindow(int process);
}
