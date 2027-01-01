using System.Runtime.InteropServices;
using System.Runtime.InteropServices.Marshalling;
using Preau.Core.Locking;

namespace Preau.Windows.Sessions;

/// <summary>Les fenêtres de l'Explorateur, onglet par onglet.</summary>
public static partial class ExplorerWindows
{
    private const uint AnyServer = 0x1 | 0x4 | 0x10;
    private const uint FullName = 0x80028000;

    private static readonly Guid ShellWindows = new("9BA05972-F6A8-11CF-A442-00A0C90A8F39");
    private static readonly Guid TopLevelBrowser = new("4C96BE40-915C-11CF-99D3-00AA004AE837");
    private static readonly StrategyBasedComWrappers Com = new();

    /// <summary>
    /// Ferme celles qui montrent un endroit interdit. Les ramener ailleurs ne suffit pas : le bouton Retour y remettrait l'élève,
    /// et il avancerait d'un dossier à chaque fois. À appeler dans la session de contrôle.
    /// </summary>
    /// <returns>Vrai si une fenêtre a été fermée.</returns>
    public static bool CloseForbidden()
    {
        string drive = Path.GetPathRoot(Environment.SystemDirectory)!;
        string profile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        bool closed = false;
        foreach ((IDispatch window, IShellBrowser browser) in List())
        {
            try
            {
                if (ReadPlace(browser) is { } place && !ExplorerPlaces.IsAllowed(place, drive, profile))
                {
                    Close(window);
                    closed = true;
                }
            }
            catch (Exception e) when (e is not OutOfMemoryException)
            {
                // La fenêtre vient de se fermer, ou change de dossier : elle sera relue au prochain passage.
            }
        }

        return closed;
    }

    private static List<(IDispatch Window, IShellBrowser Browser)> List()
    {
        List<(IDispatch, IShellBrowser)> browsers = [];
        if (CoCreateInstance(ShellWindows, 0, AnyServer, typeof(IShellWindows).GUID, out nint pointer) != 0)
        {
            return browsers; // L'Explorateur n'est pas encore là, ou redémarre.
        }

        try
        {
            IShellWindows windows = Wrap<IShellWindows>(pointer);
            windows.GetCount(out int count);
            for (int i = 0; i < count; i++)
            {
                const ushort integer = 3;
                if (windows.GetItem(new Variant { Type = integer, Value = i }, out nint window) == 0 && window != 0
                    && Wrap<IDispatch>(window) is var opened
                    && ((IServiceProvider)opened).QueryService(TopLevelBrowser, typeof(IShellBrowser).GUID, out nint browser) == 0 && browser != 0)
                {
                    browsers.Add((opened, Wrap<IShellBrowser>(browser)));
                }
            }
        }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            // L'Explorateur s'arrête : rien à surveiller.
        }

        return browsers;
    }

    private static string? ReadPlace(IShellBrowser browser)
    {
        if (browser.QueryActiveShellView(out nint view) != 0 || view == 0 || Wrap<object>(view) is not IFolderView folderView)
        {
            return null;
        }

        folderView.GetFolder(typeof(IPersistFolder2).GUID, out nint folder);
        Wrap<IPersistFolder2>(folder).GetCurFolder(out nint list);
        try
        {
            return SHGetNameFromIDList(list, FullName, out string name) == 0 ? name : null;
        }
        finally
        {
            Marshal.FreeCoTaskMem(list);
        }
    }

    /// <summary>S'il y a plusieurs onglets, Windows ne ferme que celui qui est devant, avec son propre chemin de retour.</summary>
    private static void Close(IDispatch window)
    {
        // IShellBrowser donne aussi la fenêtre, mais Windows refuse cet appel en dehors d'un fil d'écran.
        const int handle = -515;
        const ushort read = 2;
        const uint close = 0x0010;
        window.Invoke(handle, Guid.Empty, 0, read, default, out Variant found, 0, 0);
        WindowsError.ThrowIfFalse(PostMessage(found.Value, close, 0, 0), "Fermeture du dossier");
    }

    /// <summary>Prend la suite d'un pointeur COM, qui sera rendu avec l'objet.</summary>
    private static T Wrap<T>(nint pointer)
    {
        object wrapped = Com.GetOrCreateObjectForComInstance(pointer, CreateObjectFlags.None);
        Marshal.Release(pointer);
        return (T)wrapped;
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct Variant
    {
        public ushort Type;
        public ushort Reserved1;
        public ushort Reserved2;
        public ushort Reserved3;
        public nint Value;
        public nint Rest;
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct Arguments
    {
        public nint Values;
        public nint Names;
        public uint Count;
        public uint NamedCount;
    }

    // L'ordre des méthodes est celui de Windows. Celles qui ne servent pas gardent seulement leur place.
    [GeneratedComInterface]
    [Guid("00020400-0000-0000-C000-000000000046")]
    internal partial interface IDispatch
    {
        void GetTypeInfoCount();

        void GetTypeInfo();

        void GetIdsOfNames();

        void Invoke(int member, in Guid reserved, uint culture, ushort kind, in Arguments arguments, out Variant result, nint failure, nint wrongArgument);
    }

    [GeneratedComInterface]
    [Guid("85CB6900-4D95-11CF-960C-0080C7F4EE85")]
    internal partial interface IShellWindows
    {
        void GetTypeInfoCount();

        void GetTypeInfo();

        void GetIdsOfNames();

        void Invoke();

        void GetCount(out int count);

        [PreserveSig]
        int GetItem(Variant index, out nint window);
    }

    [GeneratedComInterface]
    [Guid("6D5140C1-7436-11CE-8034-00AA006009FA")]
    internal partial interface IServiceProvider
    {
        [PreserveSig]
        int QueryService(in Guid service, in Guid wanted, out nint found);
    }

    [GeneratedComInterface]
    [Guid("000214E2-0000-0000-C000-000000000046")]
    internal partial interface IShellBrowser
    {
        void GetWindow();

        void ContextSensitiveHelp();

        void InsertMenus();

        void SetMenu();

        void RemoveMenus();

        void SetStatusText();

        void EnableModeless();

        void TranslateAccelerator();

        void BrowseObject();

        void GetViewStateStream();

        void GetControlWindow();

        void SendControlMessage();

        [PreserveSig]
        int QueryActiveShellView(out nint view);
    }

    [GeneratedComInterface]
    [Guid("CDE725B0-CCC9-4519-917E-325D72FAB4CE")]
    internal partial interface IFolderView
    {
        void GetCurrentViewMode();

        void SetCurrentViewMode();

        void GetFolder(in Guid wanted, out nint folder);
    }

    [GeneratedComInterface]
    [Guid("1AC3D9F0-175C-11D1-95BE-00609797EA4F")]
    internal partial interface IPersistFolder2
    {
        void GetClassId();

        void Initialize();

        void GetCurFolder(out nint list);
    }

    [LibraryImport("user32.dll", EntryPoint = "PostMessageW", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool PostMessage(nint window, uint message, nint first, nint second);

    [LibraryImport("ole32.dll")]
    private static partial int CoCreateInstance(in Guid classId, nint outer, uint context, in Guid interfaceId, out nint instance);

    [LibraryImport("shell32.dll", StringMarshalling = StringMarshalling.Utf16)]
    private static partial int SHGetNameFromIDList(nint list, uint kind, out string name);
}
