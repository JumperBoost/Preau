using System.Net;
using System.Net.Sockets;
using System.Reflection;
using System.Security.Principal;
using Microsoft.Win32;
using Microsoft.Win32.SafeHandles;
using Preau.Core;
using Preau.Core.Aids;
using Preau.Core.Checks;
using Preau.Core.Copies;
using Preau.Core.LibreOffice;
using Preau.Core.Locking;
using Preau.Core.Settings;
using Preau.Windows.Accounts;
using Preau.Windows.Filter;

namespace Preau.Windows.Host;

/// <summary>
/// Vérifie en arrière-plan que chaque mode marche encore, avec les vrais droits du compte de contrôle.
/// Rien ne s'affiche : Windows répond avant que les logiciels démarrent.
/// </summary>
public static class HealthChecker
{
    // Assez d'outils pour savoir si le filtre est actif, sans tous les essayer.
    private static readonly string[] MustBeBlocked =
    [
        @"%SYSTEM32%\cmd.exe", @"%SYSTEM32%\WindowsPowerShell\v1.0\powershell.exe", @"%WINDIR%\regedit.exe", @"%SYSTEM32%\mshta.exe",
    ];

    private static readonly TimeSpan FilterDelay = TimeSpan.FromSeconds(45);

    internal static HealthReport Run(PreauPaths paths, string accountName, PreauSettings settings, AidCatalog catalog, Func<ExamMode, FilterPolicy> apply, WorkFolder trial)
    {
        SoftwareList software = SoftwareList.Load(paths.Software);
        Dictionary<string, CheckItem> items = [];
        using FilterProbe probe = new(accountName);
        foreach (ExamMode mode in settings.Modes)
        {
            FilterPolicy policy = apply(mode);
            CheckMode(items, probe, policy, software, catalog, mode);
        }

        AddMissing(items, paths, software, catalog, settings);
        Merge(items, CheckInternet(accountName));
        Merge(items, CheckCopies(paths, trial));
        return new HealthReport
        {
            Time = DateTimeOffset.Now,
            WindowsVersion = ReadWindowsVersion(),
            PreauVersion = PreauVersion,
            SoftwareVersion = software.Version,
            Items = [.. items.Values.OrderBy(i => i.State == CheckState.Ok).ThenBy(i => i.Name, StringComparer.CurrentCulture)],
        };
    }

    public static string PreauVersion =>
        typeof(HealthChecker).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion.Split('+')[0] ?? "?";

    /// <summary>Par exemple « 25H2, 26200.7462, Core ». « Core » est la famille « Famille ».</summary>
    public static string ReadWindowsVersion()
    {
        using RegistryKey? key = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion");
        return $"{key?.GetValue("DisplayVersion")}, {key?.GetValue("CurrentBuildNumber")}.{key?.GetValue("UBR")}, {key?.GetValue("EditionID")}";
    }

    private static void CheckMode(
        Dictionary<string, CheckItem> items, FilterProbe probe, FilterPolicy policy, SoftwareList software, AidCatalog catalog, ExamMode mode)
    {
        List<(string Id, string Name, string? AidId, string Path)> allowed = [];
        foreach (AllowedSoftware item in software.Allowed)
        {
            if (FindProgram(item.Paths) is { } path)
            {
                allowed.Add((item.Name, item.Name, null, path));
            }
        }

        foreach (Aid aid in mode.Aids.Select(catalog.Find).OfType<Aid>().Where(a => a.Kind == AidKind.Program))
        {
            if (FindProgram(aid.Paths) is { } path)
            {
                allowed.Add((aid.Id, aid.Name, aid.Id, path));
            }
        }

        string[] blocked = [.. MustBeBlocked.Where(b => policy.BlockedPaths.Contains(b) || b.Contains("PowerShell", StringComparison.Ordinal)).Select(ExpandRule)];

        // Windows met quelques secondes à relire les règles : on attend que tout soit comme prévu, ou que le délai passe.
        long limit = Environment.TickCount64 + (long)FilterDelay.TotalMilliseconds;
        while (Environment.TickCount64 < limit
            && (allowed.Any(a => probe.Test(a.Path) == ProbeResult.Blocked) || blocked.Any(b => probe.Test(b) == ProbeResult.Allowed)))
        {
            Thread.Sleep(1000);
        }

        foreach ((string id, string name, string? aidId, string path) in allowed)
        {
            CheckState state = probe.Test(path) switch
            {
                ProbeResult.Allowed => CheckState.Ok,
                ProbeResult.Blocked => CheckState.Blocked,
                ProbeResult.Missing => CheckState.Missing,
                _ => CheckState.Failed,
            };
            Merge(items, new CheckItem(id, name, state, aidId, state == CheckState.Failed ? $"erreur {probe.LastError}" : null));
        }

        foreach (string path in blocked)
        {
            string name = Path.GetFileName(path);
            Merge(items, new CheckItem(name, name, probe.Test(path) == ProbeResult.Allowed ? CheckState.Open : CheckState.Ok, Detail: "doit rester fermé"));
        }
    }

    /// <summary>
    /// Un programme du compte de contrôle essaie de sortir. L'adresse est réservée aux exemples :
    /// même sans blocage, rien n'arriverait à personne.
    /// </summary>
    private static CheckItem CheckInternet(string accountName)
    {
        using SafeAccessTokenHandle token = AccountToken.Open(accountName);
        CheckState state = WindowsIdentity.RunImpersonated(token, () =>
        {
            using Socket socket = new(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
            using CancellationTokenSource stop = new(TimeSpan.FromSeconds(3));
            try
            {
                socket.ConnectAsync(IPAddress.Parse("192.0.2.1"), 443, stop.Token).AsTask().GetAwaiter().GetResult();
                return CheckState.Open;
            }
            catch (SocketException e) when (e.SocketErrorCode is SocketError.AccessDenied or SocketError.NetworkUnreachable or SocketError.NetworkDown)
            {
                return CheckState.Ok;
            }
            catch (Exception e) when (e is SocketException or OperationCanceledException)
            {
                return CheckState.Open;
            }
        });
        return new CheckItem(CheckIds.Internet, "Internet", state, Detail: "coupé pendant un contrôle");
    }

    /// <summary>Une copie d'essai va dans le compte de contrôle et en revient, avec les droits de ce compte.</summary>
    private static CheckItem CheckCopies(PreauPaths paths, WorkFolder trial)
    {
        try
        {
            bool isFine = CopyTrial.Run(new CopyVault(Path.Combine(paths.Internal, "Essai")), trial, DateTimeOffset.Now);
            return new CheckItem(CheckIds.Copies, "Copies", isFine ? CheckState.Ok : CheckState.Failed);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            return new CheckItem(CheckIds.Copies, "Copies", CheckState.Failed, Detail: e.Message);
        }
    }

    private static void AddMissing(
        Dictionary<string, CheckItem> items, PreauPaths paths, SoftwareList software, AidCatalog catalog, PreauSettings settings)
    {
        foreach (AllowedSoftware required in software.Allowed.Where(s => s.Required && FindProgram(s.Paths) is null))
        {
            Merge(items, new CheckItem(required.Name, required.Name, CheckState.Missing));
        }

        foreach (Aid aid in settings.Modes.SelectMany(m => m.Aids).Distinct().Select(catalog.Find).OfType<Aid>())
        {
            bool present = aid.Kind switch
            {
                AidKind.Program => FindProgram(aid.Paths) is not null,
                AidKind.LibreOfficeExtension => ProfileBuilder.FindExtension(paths.Extensions, aid) is not null,
                _ => true,
            };
            if (!present || aid.Kind != AidKind.Program)
            {
                Merge(items, new CheckItem(aid.Id, aid.Name, present ? CheckState.Ok : CheckState.Missing, aid.Id));
            }
        }
    }

    /// <summary>Un même logiciel sert à plusieurs modes : le pire résultat l'emporte.</summary>
    private static void Merge(Dictionary<string, CheckItem> items, CheckItem item)
    {
        if (!items.TryGetValue(item.Id, out CheckItem? known) || known.State == CheckState.Ok)
        {
            items[item.Id] = item;
        }
    }

    public static string? FindProgram(IReadOnlyList<string> paths) =>
        paths.Select(Expand).SelectMany(FindVersions).Select(p => p.EndsWith("\\*", StringComparison.Ordinal) ? FindMain(p[..^2]) : File.Exists(p) ? p : null).FirstOrDefault(p => p is not null);

    /// <summary>« …\GeoGebra 5*\GeoGebra.exe » : dans chaque dossier de ce nom, le plus récent d'abord.</summary>
    private static IEnumerable<string> FindVersions(string path)
    {
        string[] parts = path.Split('\\');
        int version = Array.FindIndex(parts, p => p.Contains('*', StringComparison.Ordinal));
        string folder = string.Join('\\', parts[..Math.Max(version, 0)]);
        return version < 0 || version == parts.Length - 1 ? [path]
            : !Directory.Exists(folder) ? []
            : Directory.EnumerateDirectories(folder, parts[version]).OrderDescending(StringComparer.OrdinalIgnoreCase)
                .Select(f => Path.Combine([f, .. parts[(version + 1)..]]));
    }

    /// <summary>« …\LibreOffice\program\* » : celui que Préau lance. Dans un autre dossier, le plus gros : les autres l'aident ou le désinstallent.</summary>
    private static string? FindMain(string folder)
    {
        string office = Path.Combine(folder, "soffice.exe");
        return File.Exists(office) ? office : FindAll(folder)
            .OrderBy(p => Path.GetFileName(p).StartsWith("unins", StringComparison.OrdinalIgnoreCase))
            .ThenByDescending(p => new FileInfo(p).Length)
            .FirstOrDefault();
    }

    /// <summary>Les programmes d'un dossier et de ceux qu'il contient.</summary>
    public static IEnumerable<string> FindAll(string folder) => Directory.Exists(folder)
        ? Directory.EnumerateFiles(folder, "*.exe", new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true })
        : [];

    private static string Expand(string path) => Environment.ExpandEnvironmentVariables(path).Replace('/', '\\');

    private static string ExpandRule(string rulePath)
    {
        string windows = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
        return rulePath
            .Replace("%SYSTEM32%", Path.Combine(windows, "System32"), StringComparison.Ordinal)
            .Replace("%WINDIR%", windows, StringComparison.Ordinal);
    }
}
