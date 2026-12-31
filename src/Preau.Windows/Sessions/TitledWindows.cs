using System.Runtime.InteropServices;

namespace Preau.Windows.Sessions;

/// <summary>
/// Les programmes qui montrent une vraie fenêtre, avec une barre de titre, dans la session en cours. Le menu Démarrer,
/// la barre des tâches et les bulles de Windows n'en ont pas.
/// </summary>
public static unsafe partial class TitledWindows
{
    private const int Style = -16;
    private const nint TitleBar = 0x00C00000;
    private const uint Cloaked = 14;

    /// <returns>Les numéros des programmes.</returns>
    public static IReadOnlyList<int> ListPrograms() => [.. List().Select(ReadProgram).Distinct()];

    /// <summary>Le Bloc-notes, et d'autres, mettent une étoile devant leur titre tant que le texte n'est pas enregistré.</summary>
    /// <returns>Le titre de la première, sans l'étoile, ou null.</returns>
    public static string? FindUnsaved() => List().Select(ReadTitle).FirstOrDefault(t => t.StartsWith('*'))?[1..].Trim();

    private static List<nint> List()
    {
        List<nint> windows = [];
        GCHandle handle = GCHandle.Alloc(windows);
        try
        {
            EnumWindows(&Visit, GCHandle.ToIntPtr(handle));
        }
        finally
        {
            handle.Free();
        }

        return windows;
    }

    [UnmanagedCallersOnly]
    private static int Visit(nint window, nint state)
    {
        if (IsWindowVisible(window) && (GetWindowLongPtr(window, Style) & TitleBar) == TitleBar && !IsCloaked(window))
        {
            ((List<nint>)GCHandle.FromIntPtr(state).Target!).Add(window);
        }

        return 1;
    }

    private static int ReadProgram(nint window)
    {
        GetWindowThreadProcessId(window, out uint process);
        return (int)process;
    }

    private static string ReadTitle(nint window)
    {
        Span<char> title = stackalloc char[256];
        fixed (char* first = title)
        {
            return new string(title[..GetWindowText(window, first, title.Length)]);
        }
    }

    /// <summary>Windows garde des fenêtres prêtes sans les montrer, et les dit pourtant visibles.</summary>
    private static bool IsCloaked(nint window) =>
        DwmGetWindowAttribute(window, Cloaked, out int cloaked, sizeof(int)) == 0 && cloaked != 0;

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool EnumWindows(delegate* unmanaged<nint, nint, int> visit, nint state);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool IsWindowVisible(nint window);

    [LibraryImport("user32.dll", EntryPoint = "GetWindowLongPtrW")]
    private static partial nint GetWindowLongPtr(nint window, int index);

    [LibraryImport("user32.dll")]
    private static partial uint GetWindowThreadProcessId(nint window, out uint process);

    [LibraryImport("user32.dll", EntryPoint = "GetWindowTextW")]
    private static partial int GetWindowText(nint window, char* text, int size);

    [LibraryImport("dwmapi.dll")]
    private static partial int DwmGetWindowAttribute(nint window, uint attribute, out int value, uint size);
}
