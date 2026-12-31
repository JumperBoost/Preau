using System.Runtime.ExceptionServices;
using Preau.Core.Storage;

namespace Preau.Core.Copies;

internal static class FileCopier
{
    /// <summary>
    /// Copie les fichiers nouveaux ou modifiés. Un fichier retenu par un logiciel n'empêche pas de copier les suivants :
    /// l'erreur n'est levée qu'à la fin.
    /// </summary>
    /// <param name="tolerance">L'écart de date accepté : une clé arrondit à deux secondes. Null pour tout recopier.</param>
    /// <returns>Le nombre de fichiers écrits.</returns>
    public static int CopyChanged(IEnumerable<WorkFile> files, string destination, TimeSpan? tolerance, Func<WorkFile, FileStream> open)
    {
        int written = 0;
        ExceptionDispatchInfo? first = null;
        foreach (WorkFile file in files)
        {
            FileInfo target = new(Path.Combine(destination, file.RelativePath));
            if (tolerance is { } gap && target.Exists && target.Length == file.Length && (target.LastWriteTimeUtc - file.Modified.UtcDateTime).Duration() <= gap)
            {
                continue;
            }

            try
            {
                using FileStream input = open(file);
                Copy(input, target.FullName, file.Modified.UtcDateTime);
                written++;
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                first ??= ExceptionDispatchInfo.Capture(e);
            }
        }

        first?.Throw();
        return written;
    }

    public static void Copy(string source, string destination)
    {
        DateTime modified = File.GetLastWriteTimeUtc(source);
        using FileStream input = FileHash.OpenShared(source);
        Copy(input, destination, modified);
    }

    public static void Copy(FileStream input, string destination, DateTime modified)
    {
        AtomicFile.Write(destination, input.CopyTo);
        File.SetLastWriteTimeUtc(destination, modified);
    }
}
