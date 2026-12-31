using Preau.Core.Storage;

namespace Preau.Core.Changes;

/// <summary>Sait remettre un réglage de Windows comme avant.</summary>
public interface IChangeReverter
{
    void Revert(SystemChange change);
}

public sealed record RevertFailure(SystemChange Change, string Reason);

/// <summary>
/// Tout ce que Préau a changé dans Windows. Chaque changement est noté sur le disque avant d'être fait :
/// même après une panne, la désinstallation sait quoi remettre.
/// </summary>
public sealed class ChangeJournal
{
    private readonly JsonStore<List<SystemChange>> _store;
    private readonly List<SystemChange> _changes;
    private readonly Lock _lock = new();

    public ChangeJournal(string path)
    {
        _store = new JsonStore<List<SystemChange>>(path, PreauJsonContext.Default.ListSystemChange);
        List<SystemChange>? known = _store.Read();
        if (known is null && File.Exists(path))
        {
            // Repartir d'une liste vide ferait oublier des réglages à remettre.
            throw new InvalidDataException($"La liste des changements faits par Préau est illisible : {path}");
        }

        _changes = known ?? [];
    }

    public IReadOnlyList<SystemChange> Changes => _changes;

    /// <summary>À appeler avant de changer Windows. La première valeur notée est la bonne : elle date d'avant Préau.</summary>
    public void Record(SystemChange change)
    {
        lock (_lock)
        {
            if (_changes.Any(change.ConcernsSameAs))
            {
                return;
            }

            _changes.Add(change);
            try
            {
                _store.Write(_changes);
            }
            catch
            {
                // Pas noté sur le disque, donc pas noté : l'appelant ne changera rien, et le prochain essai recommencera.
                _changes.Remove(change);
                throw;
            }
        }
    }

    public bool IsRecorded(SystemChange change)
    {
        lock (_lock)
        {
            return _changes.Any(change.ConcernsSameAs);
        }
    }

    /// <summary>
    /// Remet les réglages choisis, du plus récent au plus ancien. Ce qui échoue reste noté pour un nouvel essai.
    /// </summary>
    public IReadOnlyList<RevertFailure> Revert(IChangeReverter reverter, Func<SystemChange, bool>? filter = null)
    {
        List<RevertFailure> failures = [];
        lock (_lock)
        {
            foreach (SystemChange change in _changes.Where(filter ?? (_ => true)).Reverse().ToArray())
            {
                try
                {
                    reverter.Revert(change);
                }
                catch (Exception e) when (e is not OutOfMemoryException)
                {
                    failures.Add(new RevertFailure(change, e.Message));
                    continue;
                }

                _changes.Remove(change);
                _store.Write(_changes);
            }
        }

        return failures;
    }
}
