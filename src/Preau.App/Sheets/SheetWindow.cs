using Avalonia.Controls;

namespace Preau.App.Sheets;

/// <summary>La fenêtre d'une feuille : installation et retrait.</summary>
internal static class SheetWindow
{
    public static Window Create(string title, SheetFlow flow)
    {
        Window window = PreauWindow.Create(title, new SheetView { DataContext = flow }, 1280, 720);
        window.Closing += (_, e) => e.Cancel = !flow.CanLeave && !e.IsProgrammatic;
        flow.Finished += (_, _) => window.Close();
        return window;
    }
}
