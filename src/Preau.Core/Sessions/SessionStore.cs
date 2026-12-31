using Preau.Core.Storage;

namespace Preau.Core.Sessions;

/// <summary>La dernière séance de chaque élève : l'un peut reprendre la sienne même si un autre est passé entre-temps.</summary>
public sealed class SessionStore(string folder)
{
    public IReadOnlyList<SessionState> ReadAll() => !Directory.Exists(folder)
        ? []
        : [.. Directory.EnumerateFiles(folder, "*.json").Select(f => Store(Path.GetFileNameWithoutExtension(f)).Read()).OfType<SessionState>()];

    public void Write(SessionState state) => Store(state.StudentId).Write(state);

    private JsonStore<SessionState> Store(string studentId) =>
        new(Path.Combine(folder, studentId + ".json"), PreauJsonContext.Default.SessionState);
}
