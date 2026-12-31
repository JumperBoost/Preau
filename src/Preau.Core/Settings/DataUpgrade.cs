using Preau.Core.Copies;
using Preau.Core.Storage;

namespace Preau.Core.Settings;

/// <summary>
/// Range les fichiers de la version 0.1.0, qui n'avait qu'un élève, comme les attend celle-ci.
/// Refait sans danger : ce qui est déjà rangé n'est pas touché.
/// </summary>
public static class DataUpgrade
{
    /// <returns>Vrai si quelque chose a changé.</returns>
    public static bool Run(PreauPaths paths)
    {
        bool changed = MoveCopies(paths) | MoveSession(paths);
        JsonStore<PreauSettings> store = new(paths.Settings, PreauJsonContext.Default.PreauSettings);
        if (store.Read() is { Schema: < PreauSettings.CurrentSchema } settings)
        {
            store.Write(settings.Upgrade());
            return true;
        }

        return changed;
    }

    /// <summary>Les copies étaient toutes dans un même dossier.</summary>
    private static bool MoveCopies(PreauPaths paths)
    {
        if (!Directory.Exists(paths.Copies))
        {
            return false;
        }

        string[] copies = [.. Directory.EnumerateDirectories(paths.Copies).Where(d => File.Exists(Path.Combine(d, CopyVault.RecordName)))];
        string first = Path.Combine(paths.Copies, Student.FirstId);
        foreach (string copy in copies)
        {
            Directory.CreateDirectory(first);
            Directory.Move(copy, Path.Combine(first, CopyVault.ChooseName(first, Path.GetFileName(copy))));
        }

        return copies.Length > 0;
    }

    private static bool MoveSession(PreauPaths paths)
    {
        string old = Path.Combine(paths.Internal, "seance.json");
        string current = Path.Combine(paths.Sessions, Student.FirstId + ".json");
        if (!File.Exists(old))
        {
            return false;
        }

        Directory.CreateDirectory(paths.Sessions);
        File.Move(old, current, overwrite: true);
        File.Delete(old + ".bak");
        return true;
    }
}
