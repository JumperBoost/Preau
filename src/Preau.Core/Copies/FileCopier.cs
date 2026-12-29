using Preau.Core.Storage;

namespace Preau.Core.Copies;

internal static class FileCopier
{
    /// <summary>Copie les fichiers nouveaux ou modifiés. Renvoie le nombre de fichiers écrits.</summary>
    public static int CopyChanged(IEnumerable<WorkFile> files, string destination)
    {
        int written = 0;
        foreach (WorkFile file in files)
        {
            FileInfo target = new(Path.Combine(destination, file.RelativePath));
            bool same = target.Exists
                && target.Length == file.Length
                && (target.LastWriteTimeUtc - file.Modified.UtcDateTime).Duration() < TimeSpan.FromSeconds(3);
            if (!same)
            {
                Copy(file.FullPath, target.FullName);
                written++;
            }
        }

        return written;
    }

    public static void Copy(string source, string destination)
    {
        DateTime modified = File.GetLastWriteTimeUtc(source);
        AtomicFile.Write(destination, output =>
        {
            using FileStream input = FileHash.OpenShared(source);
            input.CopyTo(output);
        });
        File.SetLastWriteTimeUtc(destination, modified);
    }
}
