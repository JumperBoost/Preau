using System.Diagnostics;
using Microsoft.Win32;
using Preau.Core.Changes;
using Preau.Core.Locking;
using Preau.Windows.Registry;
using Preau.Windows.Services;

namespace Preau.Windows.Filter;

/// <summary>
/// Pose et retire les règles AppLocker. Elles sont écrites dans le registre : la famille « Famille » de Windows
/// n'a pas les outils de stratégie, mais lit les mêmes clés.
/// </summary>
public static class SoftwareFilter
{
    private const string Root = @"SOFTWARE\Policies\Microsoft\Windows\SrpV2";
    private const string Service = "AppIDSvc";
    private const string OwnerMark = "Name=\"Préau : ";
    private const string StateKey = @"SYSTEM\CurrentControlSet\Control\Srp\Gp";
    private const string ReadDate = "LastWriteTime";

    private static readonly TimeSpan StartingDelay = TimeSpan.FromSeconds(3);
    private static readonly TimeSpan ReadingDelay = TimeSpan.FromSeconds(20);

    public static void Apply(FilterPolicy policy, ChangeJournal journal)
    {
        if (HasForeignRules())
        {
            throw new InvalidOperationException("Ce PC a déjà un filtre de logiciels, posé par un autre programme ou une organisation.");
        }

        RegistryEditor registry = new(journal);
        (string Name, IReadOnlyList<FilterRule> Rules)[] collections = [("Exe", policy.Programs), ("Appx", policy.StoreApps)];
        foreach ((string name, _) in collections)
        {
            registry.Set($@"{Root}\{name}", "EnforcementMode", 1, RegistryValueKind.DWord);
        }

        // Noté après les clés : au retour en arrière, les règles partent d'abord et laissent des clés vides.
        journal.Record(new SystemChange { Kind = ChangeKind.SoftwareFilter, Target = Root });
        bool changed = false;
        foreach ((string name, IReadOnlyList<FilterRule> rules) in collections)
        {
            if (IsApplied(name, rules))
            {
                continue;
            }

            foreach (FilterRule rule in rules)
            {
                using RegistryKey key = Microsoft.Win32.Registry.LocalMachine.CreateSubKey($@"{Root}\{name}\{rule.Id}");
                key.SetValue("Value", rule.Xml, RegistryValueKind.String);
            }

            DeleteOwnRules(name, keep: [.. rules.Select(r => r.Id)]);
            changed = true;
        }

        WindowsServices.MakeAutomatic(Service, journal);
        if (changed)
        {
            Reload();
        }
    }

    public static void Remove()
    {
        foreach (string name in new[] { "Exe", "Appx" })
        {
            if (DeleteOwnRules(name, keep: []) == 0)
            {
                using RegistryKey? key = Microsoft.Win32.Registry.LocalMachine.OpenSubKey($@"{Root}\{name}", writable: true);
                key?.DeleteValue("EnforcementMode", throwOnMissingValue: false);
            }
        }

        Reload();
    }

    /// <summary>
    /// Windows relit le registre et prépare ses propres fichiers. Revient quand c'est fini : changer le registre
    /// pendant la lecture laisserait l'ancien filtre en place.
    /// </summary>
    private static void Reload()
    {
        // Une lecture déjà commencée n'a pas vu nos règles, et Windows n'en lance pas deux à la fois.
        WaitWhile(IsReading, ReadingDelay);

        // Windows garde une date de dernière lecture et ne relit rien si elle n'a pas changé.
        // Nos règles n'en portent pas : l'effacer est la seule façon de faire prendre un changement de mode.
        using RegistryKey? state = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(StateKey, writable: true);
        state?.DeleteValue(ReadDate, throwOnMissingValue: false);

        string system = Environment.GetFolderPath(Environment.SpecialFolder.System);
        using Process process = Process.Start(new ProcessStartInfo(Path.Combine(system, "schtasks.exe"))
        {
            ArgumentList = { "/run", "/tn", @"\Microsoft\Windows\AppID\PolicyConverter" },
            CreateNoWindow = true,
            UseShellExecute = false,
            RedirectStandardError = true,
            RedirectStandardOutput = true,
        })!;
        string error = process.StandardError.ReadToEnd();
        process.WaitForExit();
        if (process.ExitCode != 0)
        {
            throw new InvalidOperationException($"Windows n'a pas relu les règles du filtre : {error.Trim()}");
        }

        WaitWhile(() => !IsReading() && state?.GetValue(ReadDate) is null, StartingDelay);
        WaitWhile(IsReading, ReadingDelay);
    }

    private static bool IsReading()
    {
        Process[] readers = Process.GetProcessesByName("appidpolicyconverter");
        foreach (Process reader in readers)
        {
            reader.Dispose();
        }

        return readers.Length > 0;
    }

    private static void WaitWhile(Func<bool> condition, TimeSpan limit)
    {
        long end = Environment.TickCount64 + (long)limit.TotalMilliseconds;
        while (condition() && Environment.TickCount64 < end)
        {
            Thread.Sleep(20);
        }
    }

    private static bool IsApplied(string collection, IReadOnlyList<FilterRule> rules)
    {
        using RegistryKey? key = Microsoft.Win32.Registry.LocalMachine.OpenSubKey($@"{Root}\{collection}");
        return key?.GetValue("EnforcementMode") is 1 && key.GetSubKeyNames().ToHashSet(StringComparer.OrdinalIgnoreCase).SetEquals(rules.Select(r => r.Id));
    }

    private static bool HasForeignRules()
    {
        using RegistryKey? root = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(Root);
        return root is not null && root.GetSubKeyNames().Any(collection =>
        {
            using RegistryKey? key = root.OpenSubKey(collection);
            return key is not null && key.GetSubKeyNames().Any(rule => !IsOwn(key, rule));
        });
    }

    /// <returns>Le nombre de règles qui restent.</returns>
    private static int DeleteOwnRules(string collection, HashSet<string> keep)
    {
        using RegistryKey? key = Microsoft.Win32.Registry.LocalMachine.OpenSubKey($@"{Root}\{collection}", writable: true);
        if (key is null)
        {
            return 0;
        }

        foreach (string rule in key.GetSubKeyNames().Where(r => !keep.Contains(r) && IsOwn(key, r)))
        {
            key.DeleteSubKeyTree(rule, throwOnMissingSubKey: false);
        }

        return key.SubKeyCount;
    }

    private static bool IsOwn(RegistryKey collection, string rule)
    {
        using RegistryKey? key = collection.OpenSubKey(rule);
        return key?.GetValue("Value") is string xml && xml.Contains(OwnerMark, StringComparison.Ordinal);
    }
}
