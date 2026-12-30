using System.Diagnostics;
using System.Runtime.InteropServices;

namespace Preau.App;

/// <summary>Évite deux fois la même fenêtre : deux Gestion ouvertes écriraient les réglages l'une sur l'autre.</summary>
internal static partial class RunningWindow
{
    private const int Restore = 9;

    /// <returns>Vrai si cette fenêtre était déjà ouverte dans cette session. Elle passe alors devant.</returns>
    public static bool BringForward(string title)
    {
        using Process current = Process.GetCurrentProcess();
        foreach (Process other in Process.GetProcessesByName(current.ProcessName))
        {
            using (other)
            {
                if (other.Id == current.Id || other.SessionId != current.SessionId || other.MainWindowTitle != title)
                {
                    continue;
                }

                nint window = other.MainWindowHandle;
                if (IsIconic(window))
                {
                    ShowWindow(window, Restore);
                }

                SetForegroundWindow(window);
                return true;
            }
        }

        return false;
    }

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool IsIconic(nint window);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool ShowWindow(nint window, int command);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool SetForegroundWindow(nint window);
}
