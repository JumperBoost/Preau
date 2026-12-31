using System.Runtime.InteropServices;

namespace Preau.Windows.Sessions;

/// <summary>La partie d'une fenêtre qui se voit et se clique.</summary>
public static partial class WindowShape
{
    /// <summary>
    /// Windows refuse une fenêtre plus basse que 39 points, quelle que soit la hauteur demandée. Le reste, même transparent,
    /// prendrait les clics destinés à ce qui est dessous.
    /// </summary>
    /// <param name="height">En pixels de l'écran.</param>
    public static void KeepTop(nint window, int height)
    {
        nint region = CreateRectRgn(0, 0, short.MaxValue, height);
        if (SetWindowRgn(window, region, true) == 0)
        {
            _ = DeleteObject(region); // Acceptée, elle appartient à Windows.
        }
    }

    [LibraryImport("gdi32.dll")]
    private static partial nint CreateRectRgn(int left, int top, int right, int bottom);

    [LibraryImport("gdi32.dll")]
    private static partial int DeleteObject(nint region);

    [LibraryImport("user32.dll")]
    private static partial int SetWindowRgn(nint window, nint region, [MarshalAs(UnmanagedType.Bool)] bool redraw);
}
