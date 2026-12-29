namespace Preau.Core.Sessions;

public enum Opening
{
    /// <summary>Feuille vierge, sans question.</summary>
    New,

    /// <summary>Feuille vierge, mais l'élève peut reprendre la copie précédente.</summary>
    OfferPrevious,

    /// <summary>Le PC s'est éteint pendant le contrôle : tout est resté en place.</summary>
    ContinueAfterFailure,
}

public static class OpeningPolicy
{
    public static Opening Decide(SessionState? previous, DateTimeOffset now, TimeSpan resumeDelay)
    {
        if (previous is null)
        {
            return Opening.New;
        }

        if (previous.IsOpen)
        {
            // Une panne d'hier ne doit pas rouvrir la copie d'hier pendant le contrôle d'aujourd'hui.
            return previous.LastActivity.LocalDateTime.Date == now.LocalDateTime.Date
                ? Opening.ContinueAfterFailure
                : Opening.New;
        }

        TimeSpan elapsed = now - previous.LastActivity;
        return elapsed >= TimeSpan.Zero && elapsed <= resumeDelay ? Opening.OfferPrevious : Opening.New;
    }
}
