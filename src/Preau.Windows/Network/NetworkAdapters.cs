using System.Runtime.InteropServices;
using Preau.Core;
using Preau.Core.Storage;

namespace Preau.Windows.Network;

/// <summary>
/// Coupe les cartes réseau pendant que la session de contrôle est à l'écran. Windows les rallume seul au redémarrage :
/// une panne ne peut pas laisser le PC sans Internet.
/// </summary>
public sealed unsafe partial class NetworkAdapters(string statePath)
{
    private const string NetworkClass = "{4d36e972-e325-11ce-bfc1-08002be10318}";
    private const uint FilterClassAndPresent = 0x200 | 0x100;
    private const uint DisabledProblem = 22;
    private const uint HasProblem = 0x400;
    private const uint DisableQuietly = 0x4;

    // Cartes virtuelles de Windows et des VPN : sans carte physique, elles ne mènent nulle part.
    private static readonly string[] VirtualRoots = [@"ROOT\", @"SWD\", @"HTREE\"];

    private readonly JsonStore<List<string>> _store = new(statePath, PreauJsonContext.Default.ListString);

    public bool IsCut => _store.Read() is { Count: > 0 };

    /// <summary>Coupe les cartes allumées. À rappeler souvent : un téléphone branché en USB ajoute une carte.</summary>
    /// <returns>Les cartes que Windows a refusé de couper.</returns>
    public IReadOnlyList<string> Cut()
    {
        List<string> cut = _store.Read() ?? [];
        List<string> refused = [];
        foreach (string device in List())
        {
            if (!TryLocate(device, out uint node) || !IsEnabled(node))
            {
                continue;
            }

            // Noter avant de couper : l'inverse pourrait oublier une carte à rallumer.
            if (!cut.Contains(device))
            {
                cut.Add(device);
                _store.Write(cut);
            }

            if (CM_Disable_DevNode(node, DisableQuietly) != 0)
            {
                refused.Add(device);
            }
        }

        return refused;
    }

    /// <summary>Rallume seulement les cartes que Préau a coupées.</summary>
    /// <returns>Les cartes à rallumer au prochain essai.</returns>
    public IReadOnlyList<string> Restore()
    {
        List<string> remaining = [];
        if (_store.Read() is not { Count: > 0 } cut)
        {
            return remaining;
        }

        foreach (string device in cut)
        {
            // Une carte débranchée depuis n'a rien à rallumer.
            if (TryLocate(device, out uint node) && !IsEnabled(node) && CM_Enable_DevNode(node, 0) != 0)
            {
                remaining.Add(device);
            }
        }

        _store.Write(remaining);
        return remaining;
    }

    internal static IReadOnlyList<string> List()
    {
        if (CM_Get_Device_ID_List_Size(out uint length, NetworkClass, FilterClassAndPresent) != 0 || length == 0)
        {
            return [];
        }

        char[] buffer = new char[length];
        fixed (char* pointer = buffer)
        {
            if (CM_Get_Device_ID_List(NetworkClass, pointer, length, FilterClassAndPresent) != 0)
            {
                return [];
            }
        }

        return
        [
            .. new string(buffer).Split('\0', StringSplitOptions.RemoveEmptyEntries)
                .Where(d => !VirtualRoots.Any(v => d.StartsWith(v, StringComparison.OrdinalIgnoreCase))),
        ];
    }

    internal static bool IsEnabled(string device) => TryLocate(device, out uint node) && IsEnabled(node);

    private static bool TryLocate(string device, out uint node) => CM_Locate_DevNode(out node, device, 0) == 0;

    private static bool IsEnabled(uint node) =>
        CM_Get_DevNode_Status(out uint status, out uint problem, node, 0) == 0
        && !((status & HasProblem) != 0 && problem == DisabledProblem);

    private const string Library = "cfgmgr32.dll";

    [LibraryImport(Library, EntryPoint = "CM_Get_Device_ID_List_SizeW", StringMarshalling = StringMarshalling.Utf16)]
    private static partial uint CM_Get_Device_ID_List_Size(out uint length, string filter, uint flags);

    [LibraryImport(Library, EntryPoint = "CM_Get_Device_ID_ListW", StringMarshalling = StringMarshalling.Utf16)]
    private static partial uint CM_Get_Device_ID_List(string filter, char* buffer, uint length, uint flags);

    [LibraryImport(Library, EntryPoint = "CM_Locate_DevNodeW", StringMarshalling = StringMarshalling.Utf16)]
    private static partial uint CM_Locate_DevNode(out uint node, string device, uint flags);

    [LibraryImport(Library)]
    private static partial uint CM_Get_DevNode_Status(out uint status, out uint problem, uint node, uint flags);

    [LibraryImport(Library)]
    private static partial uint CM_Disable_DevNode(uint node, uint flags);

    [LibraryImport(Library)]
    private static partial uint CM_Enable_DevNode(uint node, uint flags);
}
