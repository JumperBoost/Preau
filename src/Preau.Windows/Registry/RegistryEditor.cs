using System.Globalization;
using Microsoft.Win32;
using Preau.Core.Changes;

namespace Preau.Windows.Registry;

/// <summary>Écrit dans HKEY_LOCAL_MACHINE en notant d'abord l'ancienne valeur.</summary>
public sealed class RegistryEditor(ChangeJournal journal)
{
    public void Set(string key, string name, object value, RegistryValueKind kind)
    {
        RecordMissingKeys(key);
        using (RegistryKey? current = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(key))
        {
            journal.Record(new SystemChange
            {
                Kind = ChangeKind.RegistryValue,
                Target = key,
                Name = name,
                Previous = Serialize(current, name),
            });
        }

        using RegistryKey opened = Microsoft.Win32.Registry.LocalMachine.CreateSubKey(key);
        opened.SetValue(name, value, kind);
    }

    internal static void RevertValue(SystemChange change)
    {
        using RegistryKey? key = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(change.Target, writable: true);
        if (change.Previous is null)
        {
            key?.DeleteValue(change.Name ?? "", throwOnMissingValue: false);
            return;
        }

        (object value, RegistryValueKind kind) = Deserialize(change.Previous);
        if (key is not null)
        {
            key.SetValue(change.Name ?? "", value, kind);
            return;
        }

        using RegistryKey created = Microsoft.Win32.Registry.LocalMachine.CreateSubKey(change.Target);
        created.SetValue(change.Name ?? "", value, kind);
    }

    /// <summary>Retire une clé que Préau a créée, sauf si un autre programme s'en sert depuis.</summary>
    internal static void RevertKey(SystemChange change)
    {
        using (RegistryKey? key = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(change.Target))
        {
            if (key is null || key.ValueCount > 0 || key.SubKeyCount > 0)
            {
                return;
            }
        }

        Microsoft.Win32.Registry.LocalMachine.DeleteSubKey(change.Target, throwOnMissingSubKey: false);
    }

    private void RecordMissingKeys(string key)
    {
        string[] parts = key.Split('\\');
        for (int n = 1; n <= parts.Length; n++)
        {
            string partial = string.Join('\\', parts[..n]);
            using RegistryKey? existing = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(partial);
            if (existing is null)
            {
                journal.Record(new SystemChange { Kind = ChangeKind.RegistryKey, Target = partial });
            }
        }
    }

    private static string? Serialize(RegistryKey? key, string name)
    {
        object? value = key?.GetValue(name, null, RegistryValueOptions.DoNotExpandEnvironmentNames);
        return value switch
        {
            null => null,
            int number => $"{RegistryValueKind.DWord}|{number.ToString(CultureInfo.InvariantCulture)}",
            string text => $"{key!.GetValueKind(name)}|{text}",
            _ => throw new NotSupportedException($"Type de valeur non géré dans {key!.Name}\\{name}."),
        };
    }

    private static (object Value, RegistryValueKind Kind) Deserialize(string previous)
    {
        int separator = previous.IndexOf('|', StringComparison.Ordinal);
        RegistryValueKind kind = Enum.Parse<RegistryValueKind>(previous[..separator]);
        string text = previous[(separator + 1)..];
        return (kind == RegistryValueKind.DWord ? int.Parse(text, CultureInfo.InvariantCulture) : text, kind);
    }
}
