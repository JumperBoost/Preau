using System.Diagnostics;

namespace Preau.Windows.Install;

/// <summary>Les fenêtres de Préau, dans toutes les sessions Windows.</summary>
public static class PreauScreens
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(10);

    /// <summary>
    /// Ferme toutes les autres fenêtres de Préau, même dans la session d'une autre personne : Windows refuserait de remplacer
    /// ou d'effacer le programme. À appeler après avoir vérifié qu'aucun contrôle n'est en cours.
    /// </summary>
    public static void CloseOthers()
    {
        foreach (Process screen in Process.GetProcessesByName("Preau"))
        {
            using (screen)
            {
                if (screen.Id == Environment.ProcessId)
                {
                    continue;
                }

                try
                {
                    // Une fenêtre d'une autre session ne reçoit pas cette demande.
                    if (!screen.CloseMainWindow() || !screen.WaitForExit(Timeout))
                    {
                        screen.Kill();
                        screen.WaitForExit(Timeout);
                    }
                }
                catch (InvalidOperationException)
                {
                    // Fermé entre-temps.
                }
            }
        }
    }
}
