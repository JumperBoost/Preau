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
    public static IReadOnlyList<int> ListPrograms()
    {
        HashSet<int> programs = [];
        GCHandle handle = GCHandle.Alloc(programs);
        try
        {
            EnumWindows(&Visit, GCHandle.ToIntPtr(handle));
        }
        finally
        {
            handle.Free();
        }

        return [.. programs];
    }

    [UnmanagedCallersOnly]
    private static int Visit(nint window, nint state)
    {
        if (IsWindowVisible(window) && (GetWindowLongPtr(window, Style) & TitleBar) == TitleBar && !IsCloaked(window))
        {
            GetWindowThreadProcessId(window, out uint process);
            ((HashSet<int>)GCHandle.FromIntPtr(state).Target!).Add((int)process);
        }

        return 1;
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

    [LibraryImport("dwmapi.dll")]
    private static partial int DwmGetWindowAttribute(nint window, uint attribute, out int value, uint size);
}
