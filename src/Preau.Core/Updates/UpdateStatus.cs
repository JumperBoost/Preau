namespace Preau.Core.Updates;

/// <summary>La dernière recherche de mise à jour.</summary>
public sealed record UpdateStatus
{
    private static readonly TimeSpan Daily = TimeSpan.FromHours(20);

    // Un PC qui vient de s'allumer n'a pas encore Internet : on n'attend pas le lendemain.
    private static readonly TimeSpan[] Retries = [.. new[] { 1, 5, 15, 60 }.Select(m => TimeSpan.FromMinutes(m))];

    public required DateTimeOffset Checked { get; init; }

    /// <summary>Une version plus récente, déjà téléchargée et vérifiée.</summary>
    public string? Ready { get; init; }

    /// <summary>Pourquoi la recherche n'a pas abouti.</summary>
    public string? Problem { get; init; }

    /// <summary>Combien de recherches ont échoué de suite.</summary>
    public int Failures { get; init; }

    /// <summary>Quand cette version a été lancée. Si elle n'a pas pu s'installer, la même ne revient pas avant la recherche suivante.</summary>
    public DateTimeOffset? Tried { get; init; }

    public bool IsSearchDue(DateTimeOffset now, Version current)
    {
        TimeSpan pause = Problem is null ? Daily : Retries[Math.Clamp(Failures, 1, Retries.Length) - 1];
        return Ready == current.ToString() || now < Checked || now - Checked > pause;
    }

    public bool IsInstallDue(Version current) => Tried is null && Version.TryParse(Ready, out Version? ready) && ready > current;
}
