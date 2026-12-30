using System.IO.Compression;

namespace Preau.Windows.Install;

/// <summary>Le dossier du programme : le remplacer sans jamais laisser une moitié de version, ou l'effacer.</summary>
public sealed class ProgramFolder(string path)
{
    private readonly string _next = path + ".nouveau";
    private readonly string _previous = path + ".ancien";

    /// <summary>Déplie la nouvelle version à côté, puis l'échange. L'ancienne reste jusqu'à <see cref="Keep"/>.</summary>
    public void Replace(Stream zip)
    {
        Delete(_next);
        using (ZipArchive archive = new(zip, ZipArchiveMode.Read, leaveOpen: true))
        {
            archive.ExtractToDirectory(_next);
        }

        Delete(_previous);
        if (Directory.Exists(path))
        {
            Retry(() => Directory.Move(path, _previous));
        }

        Retry(() => Directory.Move(_next, path));
    }

    /// <summary>La nouvelle version marche : l'ancienne peut partir.</summary>
    public void Keep() => Delete(_previous);

    /// <summary>La nouvelle version ne marche pas : l'ancienne revient.</summary>
    public void Restore()
    {
        if (Directory.Exists(_previous))
        {
            Delete(path);
            Retry(() => Directory.Move(_previous, path));
        }
    }

    /// <summary>
    /// Efface tout le dossier, même si le programme qui le demande est dedans. Windows refuse d'effacer
    /// un programme ouvert, mais accepte de le déplacer : ses fichiers attendent ailleurs la fin de l'écran.
    /// </summary>
    /// <returns>Le dossier à effacer une fois le programme fermé.</returns>
    public string? DeleteWhileRunning()
    {
        Delete(_next);
        Delete(_previous);
        if (!Directory.Exists(path))
        {
            return null;
        }

        string waiting = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "Temp", $"Preau-{Guid.NewGuid():N}");
        Directory.CreateDirectory(waiting);
        foreach (string file in Directory.EnumerateFiles(path, "*", SearchOption.AllDirectories))
        {
            try
            {
                File.Delete(file);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                Retry(() => File.Move(file, Path.Combine(waiting, Path.GetFileName(file))));
            }
        }

        Delete(path);
        return waiting;
    }

    private static void Delete(string folder)
    {
        if (Directory.Exists(folder))
        {
            Retry(() => Directory.Delete(folder, recursive: true));
        }
    }

    /// <summary>Un antivirus ou un service qui s'arrête peut garder un fichier quelques secondes.</summary>
    private static void Retry(Action action)
    {
        for (int attempt = 1; ; attempt++)
        {
            try
            {
                action();
                return;
            }
            catch (Exception e) when (attempt < 20 && e is IOException or UnauthorizedAccessException)
            {
                Thread.Sleep(500);
            }
        }
    }
}
