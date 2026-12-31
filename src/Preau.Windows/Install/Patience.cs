namespace Preau.Windows.Install;

/// <summary>Un antivirus, l'Explorateur ou un service qui s'arrête peut garder un fichier quelques secondes.</summary>
internal static class Patience
{
    public static void Retry(Action action, int attempts = 20)
    {
        for (int attempt = 1; ; attempt++)
        {
            try
            {
                action();
                return;
            }
            catch (Exception e) when (attempt < attempts && IsHeld(e))
            {
                Thread.Sleep(500);
            }
        }
    }

    /// <returns>Faux si Windows refuse encore d'effacer.</returns>
    public static bool TryDelete(Action delete, int attempts = 1)
    {
        try
        {
            Retry(delete, attempts);
            return true;
        }
        catch (Exception e) when (IsHeld(e))
        {
            return false;
        }
    }

    private static bool IsHeld(Exception e) => e is IOException or UnauthorizedAccessException;
}
