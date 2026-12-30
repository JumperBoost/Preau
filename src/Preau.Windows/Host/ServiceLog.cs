using System.Globalization;

namespace Preau.Windows.Host;

/// <summary>Le journal du service. Ne contient jamais ce que l'élève écrit.</summary>
public sealed class ServiceLog(string path)
{
    private const long Limit = 512 * 1024;

    private readonly Lock _lock = new();

    public void Write(string message)
    {
        lock (_lock)
        {
            try
            {
                if (File.Exists(path) && new FileInfo(path).Length > Limit)
                {
                    File.Move(path, path + ".ancien", overwrite: true);
                }

                File.AppendAllText(path, $"{DateTimeOffset.Now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture)} {message}\r\n");
            }
            catch (IOException)
            {
                // Un disque plein ne doit pas arrêter le contrôle.
            }
        }
    }
}
