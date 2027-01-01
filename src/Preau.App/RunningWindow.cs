using System.Diagnostics;
using System.Runtime.InteropServices;

namespace Preau.App;

/// <summary>Évite deux fois la même fenêtre : deux Gestion ouvertes écriraient les réglages l'une sur l'autre.</summary>
internal static partial class RunningWindow
{
    private const int Restore = 9;

    private static Mutex? _management;

    /// <summary>La fenêtre de ce programme est Gestion. Son titre ne le dit pas : l'espace d'un élève a le même.</summary>
    public static void MarkAsManagement() => _management ??= new Mutex(initiallyOwned: false, ManagementMark(Environment.ProcessId));

    /// <returns>Vrai si cette fenêtre était déjà ouverte dans cette session. Elle passe alors devant.</returns>
    public static bool BringForward(string title, bool isManagement = false)
    {
        using Process current = Process.GetCurrentProcess();
        foreach (Process other in Process.GetProcessesByName(current.ProcessName))
        {
            using (other)
            {
                if (other.Id == current.Id || other.SessionId != current.SessionId || other.MainWindowTitle != title
                    || IsManagement(other.Id) != isManagement)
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

    private static bool IsManagement(int process)
    {
        try
        {
            bool isMarked = Mutex.TryOpenExisting(ManagementMark(process), out Mutex? mark);
            mark?.Dispose();
            return isMarked;
        }
        catch (UnauthorizedAccessException)
        {
            return true; // La marque est là, mais elle appartient à un administrateur.
        }
    }

    private static string ManagementMark(int process) => $@"Local\Preau.Gestion.{process}";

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
