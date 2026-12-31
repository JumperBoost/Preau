using System.Security.Cryptography;

namespace Preau.Core.Copies;

/// <summary>Le trajet complet d'une copie, sans élève : remise dans le compte, gardée, puis effacée du compte.</summary>
public static class CopyTrial
{
    private const string FileName = "essai.bin";

    /// <param name="vault">Un dossier à part, pour que cet essai n'apparaisse jamais avec les vraies copies.</param>
    /// <param name="work">Un dossier du compte de contrôle, avec ses droits.</param>
    /// <returns>Faux si un fichier manque ou diffère en chemin.</returns>
    public static bool Run(CopyVault vault, WorkFolder work, DateTimeOffset now)
    {
        string copy = vault.Create(new CopyRecord { Start = now, ModeName = "Essai" });
        string kept = Path.Combine(vault.FilesPath(copy), FileName);
        try
        {
            File.WriteAllBytes(kept, RandomNumberGenerator.GetBytes(4096));
            bool isRestored = vault.RestoreMissing(copy, work) == 1 && work.ListWork().Count == 1 && vault.Contains(copy, work);
            File.Delete(kept);
            bool isKept = vault.Save(copy, work) == 1 && vault.Contains(copy, work);
            work.Clear(vault, copy);
            return isRestored && isKept && work.ListWork().Count == 0;
        }
        finally
        {
            File.Delete(kept);
            vault.DeleteIfEmpty(copy);
        }
    }
}
