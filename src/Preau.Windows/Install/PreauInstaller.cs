using System.Globalization;
using System.Runtime.InteropServices;
using Microsoft.Win32;
using Preau.Core;
using Preau.Core.Link;
using Preau.Windows.Host;
using Preau.Windows.Services;

namespace Preau.Windows.Install;

/// <summary>Déclare Préau à Windows, ou l'en retire. Les blocages et le compte sont l'affaire du service.</summary>
public sealed partial class PreauInstaller(PreauPaths paths)
{
    /// <summary>Ouvre l'installation. Lancé par le fichier d'installation.</summary>
    public const string SetupArgument = "--installation";

    /// <summary>Ouvre l'écran de retrait, depuis Paramètres, Applications installées.</summary>
    public const string RemoveArgument = "--retrait";

    /// <summary>Une mise à jour lancée par le service : aucun écran, rien à répondre.</summary>
    public const string SilentArgument = "--silencieux";

    /// <summary>Ouvre Gestion, en demandant les droits d'un administrateur.</summary>
    public const string ManagementArgument = "--gestion";

    private const string UninstallKey = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\Preau";
    private const uint DelayUntilRestart = 4;

    private static readonly TimeSpan ServiceTimeout = TimeSpan.FromSeconds(30);

    /// <summary>Crée le service ou le remet en état, puis attend qu'il réponde.</summary>
    public async Task InstallServiceAsync()
    {
        WindowsServices.Install(
            PreauHost.ServiceName, "Préau", "Prépare et surveille le compte réservé aux contrôles.", $"\"{paths.Service}\"");
        WindowsServices.Run(PreauHost.ServiceName);
        Register();
        await WaitForServiceAsync().ConfigureAwait(false);
    }

    /// <summary>Les applications installées et le menu Démarrer. À refaire après chaque mise à jour, pour le numéro de version.</summary>
    public void Register()
    {
        RegisterUninstall();
        StartMenuShortcut.Create(paths.App);
    }

    public static async Task WaitForServiceAsync()
    {
        LinkClient link = new();
        long limit = Environment.TickCount64 + (long)ServiceTimeout.TotalMilliseconds;
        while (!(await link.SendAsync(new Request { Kind = RequestKind.Status }).ConfigureAwait(false)).Ok)
        {
            if (Environment.TickCount64 > limit)
            {
                throw new TimeoutException("Le service de Préau ne démarre pas.");
            }

            await Task.Delay(500).ConfigureAwait(false);
        }
    }

    /// <summary>Dernière étape du retrait : le service, les fichiers et l'inscription dans Windows.</summary>
    public void Remove()
    {
        if (WindowsServices.Exists(PreauHost.ServiceName))
        {
            WindowsServices.StopAndWait(PreauHost.ServiceName, ServiceTimeout);
            WindowsServices.Remove(PreauHost.ServiceName);
        }

        StartMenuShortcut.Delete();
        if (Directory.Exists(paths.Data))
        {
            Directory.Delete(paths.Data, recursive: true);
        }

        if (new ProgramFolder(paths.Program).DeleteWhileRunning() is { } waiting)
        {
            DeleteAfterRestart(waiting);
        }

        // En dernier : tant que quelque chose reste, Préau garde sa place dans les applications installées.
        Microsoft.Win32.Registry.LocalMachine.DeleteSubKeyTree(UninstallKey, throwOnMissingSubKey: false);
    }

    private void RegisterUninstall()
    {
        using RegistryKey key = Microsoft.Win32.Registry.LocalMachine.CreateSubKey(UninstallKey);
        key.SetValue("DisplayName", "Préau");
        key.SetValue("DisplayVersion", HealthChecker.PreauVersion);
        key.SetValue("DisplayIcon", paths.App);
        key.SetValue("Publisher", "Préau, logiciel libre");
        key.SetValue("InstallLocation", paths.Program);
        key.SetValue("InstallDate", DateTime.Now.ToString("yyyyMMdd", CultureInfo.InvariantCulture));
        key.SetValue("UninstallString", $"\"{paths.App}\" {RemoveArgument}");
        key.SetValue("NoModify", 1, RegistryValueKind.DWord);
        key.SetValue("NoRepair", 1, RegistryValueKind.DWord);
        long size = Directory.EnumerateFiles(paths.Program, "*", SearchOption.AllDirectories).Sum(f => new FileInfo(f).Length);
        key.SetValue("EstimatedSize", (int)(size / 1024), RegistryValueKind.DWord);
    }

    /// <summary>Le programme encore ouvert part au prochain démarrage de Windows. Son dossier a un nom unique.</summary>
    private static void DeleteAfterRestart(string folder)
    {
        foreach (string file in Directory.EnumerateFiles(folder))
        {
            MoveFileEx(file, null, DelayUntilRestart);
        }

        MoveFileEx(folder, null, DelayUntilRestart);
    }

    [LibraryImport("kernel32.dll", EntryPoint = "MoveFileExW", StringMarshalling = StringMarshalling.Utf16)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool MoveFileEx(string source, string? target, uint flags);
}
