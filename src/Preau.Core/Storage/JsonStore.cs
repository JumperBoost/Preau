using System.Text.Json;
using System.Text.Json.Serialization.Metadata;

namespace Preau.Core.Storage;

/// <summary>Garde un objet dans un fichier JSON, avec la version précédente en secours.</summary>
public sealed class JsonStore<T>(string path, JsonTypeInfo<T> typeInfo)
    where T : class
{
    private string BackupPath => path + ".bak";

    public T? Read() => TryRead(path) ?? TryRead(BackupPath);

    public void Write(T value)
    {
        string json = JsonSerializer.Serialize(value, typeInfo);

        // Le secours ne reçoit que des fichiers lisibles : un fichier abîmé ne remplace pas le bon.
        if (TryRead(path) is not null)
        {
            File.Copy(path, BackupPath, overwrite: true);
        }

        AtomicFile.WriteAllText(path, json);
    }

    private T? TryRead(string file)
    {
        try
        {
            using FileStream stream = File.OpenRead(file);
            return JsonSerializer.Deserialize(stream, typeInfo);
        }
        catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException)
        {
            return null;
        }
    }
}
