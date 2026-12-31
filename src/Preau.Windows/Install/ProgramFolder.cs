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
        ZipFile.ExtractToDirectory(zip, _next);
        Swap();
    }

    /// <summary>La même chose, à partir d'un programme déjà déplié.</summary>
    public void CopyFrom(string source)
    {
        Delete(_next);
        Directory.CreateDirectory(_next);
        foreach (string file in Directory.GetFiles(source, "*", SearchOption.AllDirectories))
        {
            string target = Path.Combine(_next, Path.GetRelativePath(source, file));
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            File.Copy(file, target);
        }

        Swap();
    }

    private void Swap()
    {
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
    /// Vide et efface le dossier, même si le programme qui le demande est dedans. Windows refuse d'effacer
    /// un programme ouvert, mais accepte de le déplacer : ses fichiers attendent ailleurs la fin de l'écran.
    /// Si un seul fichier refuse de partir, tous reviennent : il faut Préau entier pour recommencer le retrait.
    /// </summary>
    /// <returns>Ce qui reste à effacer au redémarrage, les fichiers avant leur dossier.</returns>
    public IReadOnlyList<string> DeleteWhileRunning()
    {
        Delete(_next);
        Delete(_previous);
        if (!Directory.Exists(path))
        {
            return [];
        }

        string waiting = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "Temp", $"Preau-{Guid.NewGuid():N}");
        Directory.CreateDirectory(waiting);
        List<(string From, string To)> moved = [];
        try
        {
            foreach (string file in Directory.GetFiles(path, "*", SearchOption.AllDirectories))
            {
                string target = Path.Combine(waiting, $"{moved.Count}-{Path.GetFileName(file)}");
                Retry(() => File.Move(file, target));
                moved.Add((file, target));
            }
        }
        catch
        {
            foreach ((string from, string to) in moved)
            {
                File.Move(to, from);
            }

            Directory.Delete(waiting);
            throw;
        }

        List<string> left = [.. moved.Select(m => m.To).Where(f => !TryDelete(() => File.Delete(f)))];
        if (!TryDelete(() => Directory.Delete(waiting)))
        {
            left.Add(waiting);
        }

        // Il est vide, mais une autre fenêtre peut encore le tenir. S'il est réinstallé avant le redémarrage, Windows n'y touchera pas.
        if (!TryDelete(() => Delete(path)))
        {
            left.Add(path);
        }

        return left;
    }

    private static bool TryDelete(Action delete)
    {
        try
        {
            delete();
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return false;
        }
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
