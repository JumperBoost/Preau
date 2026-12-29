using System.Text;

namespace Preau.Core.Storage;

/// <summary>Écrit un fichier d'un coup : une coupure de courant laisse l'ancien ou le nouveau, jamais un mélange.</summary>
public static class AtomicFile
{
    public const string TemporarySuffix = ".preau-tmp";

    public static void WriteAllText(string path, string text)
    {
        Write(path, stream => stream.Write(new UTF8Encoding(false).GetBytes(text)));
    }

    public static void Write(string path, Action<Stream> write)
    {
        string? folder = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(folder))
        {
            Directory.CreateDirectory(folder);
        }

        string temporary = path + TemporarySuffix;
        try
        {
            using (FileStream stream = new(temporary, FileMode.Create, FileAccess.Write, FileShare.None))
            {
                write(stream);
                stream.Flush(flushToDisk: true);
            }

            File.Move(temporary, path, overwrite: true);
        }
        catch
        {
            TryDelete(temporary);
            throw;
        }
    }

    private static void TryDelete(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // La clé a pu être retirée : l'erreur d'origine compte plus que ce reste.
        }
    }
}
