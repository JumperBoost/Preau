using Preau.Core.Copies;
using Preau.Core.Storage;

namespace Preau.Core.Settings;

/// <summary>
/// Range les fichiers de la version 0.1.0, qui n'avait qu'un élève, comme les attend celle-ci.
/// Refait sans danger : ce qui est déjà rangé n'est pas touché, et ce qui a résisté attend le prochain démarrage.
/// </summary>
public static class DataUpgrade
{
    /// <returns>Vrai si quelque chose a changé.</returns>
    public static bool Run(PreauPaths paths, Action<string>? log = null) =>
        // Les réglages d'abord : une copie qui résiste ne doit pas laisser l'élève sans son nom ni ses aides.
        UpgradeSettings(paths) | MoveSession(paths) | MoveCopies(paths, log);

    private static bool UpgradeSettings(PreauPaths paths)
    {
        JsonStore<PreauSettings> store = new(paths.Settings, PreauJsonContext.Default.PreauSettings);
        if (store.Read() is not { Schema: < PreauSettings.CurrentSchema } settings)
        {
            return false;
        }

        store.Write(settings.Upgrade());
        return true;
    }

    /// <summary>Les copies étaient toutes dans un même dossier.</summary>
    private static bool MoveCopies(PreauPaths paths, Action<string>? log)
    {
        if (!Directory.Exists(paths.Copies))
        {
            return false;
        }

        string first = Path.Combine(paths.Copies, Student.FirstId);
        int moved = 0;
        foreach (string copy in Directory.GetDirectories(paths.Copies).Where(d => File.Exists(Path.Combine(d, CopyVault.RecordName))))
        {
            try
            {
                Directory.CreateDirectory(first);
                Directory.Move(copy, Path.Combine(first, CopyVault.ChooseName(first, Path.GetFileName(copy))));
                moved++;
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                log?.Invoke($"Copie « {Path.GetFileName(copy)} » pas encore rangée : {e.Message}");
            }
        }

        return moved > 0;
    }

    private static bool MoveSession(PreauPaths paths)
    {
        string old = Path.Combine(paths.Internal, "seance.json");
        if (!File.Exists(old))
        {
            return false;
        }

        Directory.CreateDirectory(paths.Sessions);
        File.Move(old, Path.Combine(paths.Sessions, Student.FirstId + ".json"), overwrite: true);
        File.Delete(old + ".bak");
        return true;
    }
}
