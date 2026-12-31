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

    // Le moteur de filtrage de Windows : sans lui, Préau ne peut pas couper Internet.
    private const string FirewallEngine = "BFE";

    private static readonly TimeSpan ServiceTimeout = TimeSpan.FromSeconds(30);

    public static bool IsInstalled => WindowsServices.Exists(PreauHost.ServiceName);

    /// <summary>
    /// Met le programme en place. Si Préau est déjà là, une version qui ne démarre pas ne remplace jamais celle qui marchait.
    /// </summary>
    public async Task PutProgramAsync(Action<ProgramFolder> put)
    {
        ProgramFolder folder = new(paths.Program);
        if (!IsInstalled)
        {
            put(folder);
            folder.Keep();
            return;
        }

        PreauScreens.CloseOthers();
        Stop();
        try
        {
            put(folder);
            WindowsServices.Run(PreauHost.ServiceName);
            await WaitForServiceAsync().ConfigureAwait(false);
        }
        catch
        {
            Stop();
            folder.Restore();
            WindowsServices.Run(PreauHost.ServiceName);
            throw;
        }

        folder.Keep();
    }

    /// <summary>Crée le service ou le remet en état, puis attend qu'il réponde.</summary>
    public async Task InstallServiceAsync()
    {
        WindowsServices.Install(
            PreauHost.ServiceName, "Préau", "Prépare et surveille le compte réservé aux contrôles.", $"\"{paths.Service}\"", FirewallEngine);
        WindowsServices.Run(PreauHost.ServiceName);
        Register();
        await WaitForServiceAsync().ConfigureAwait(false);
    }

    /// <summary>Les applications installées, le menu Démarrer et le Bureau. À refaire après chaque mise à jour, pour le numéro de version.</summary>
    public void Register()
    {
        RegisterUninstall();
        Shortcuts.Create(paths.App);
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
        if (IsInstalled)
        {
            WindowsServices.StopAndWait(PreauHost.ServiceName, ServiceTimeout);
            WindowsServices.Remove(PreauHost.ServiceName);
        }

        PreauScreens.CloseOthers();
        if (Directory.Exists(paths.Data))
        {
            Directory.Delete(paths.Data, recursive: true);
        }

        foreach (string left in new ProgramFolder(paths.Program).DeleteWhileRunning())
        {
            MoveFileEx(left, null, DelayUntilRestart);
        }

        // En dernier : tant que le programme est là, on peut le retrouver et recommencer.
        Shortcuts.Delete();
        Microsoft.Win32.Registry.LocalMachine.DeleteSubKeyTree(UninstallKey, throwOnMissingSubKey: false);
    }

    private static void Stop()
    {
        if (WindowsServices.IsRunning(PreauHost.ServiceName))
        {
            WindowsServices.StopAndWait(PreauHost.ServiceName, ServiceTimeout);
        }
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

    [LibraryImport("kernel32.dll", EntryPoint = "MoveFileExW", StringMarshalling = StringMarshalling.Utf16)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool MoveFileEx(string source, string? target, uint flags);
}
