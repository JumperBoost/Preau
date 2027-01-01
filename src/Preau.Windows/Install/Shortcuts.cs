using System.Runtime.InteropServices;
using System.Runtime.InteropServices.Marshalling;

namespace Preau.Windows.Install;

/// <summary>« Préau » dans le menu Démarrer et sur le Bureau de tous les comptes, sauf celui de contrôle : il n'a pas accès au Bureau commun.</summary>
public static partial class Shortcuts
{
    private static readonly Guid ShellLink = new("00021401-0000-0000-C000-000000000046");

    private static string[] Locations =>
    [
        .. new[] { Environment.SpecialFolder.CommonPrograms, Environment.SpecialFolder.CommonDesktopDirectory }
            .Select(folder => Path.Combine(Environment.GetFolderPath(folder), "Préau.lnk")),
    ];

    public static void Create(string program) => Write(program, "Contrôles sur l'ordinateur", Locations);

    /// <summary>Le contenu d'un raccourci, pour le poser dans un dossier où Préau n'écrit qu'au nom de l'élève.</summary>
    public static byte[] Build(string program, string description)
    {
        string folder = Directory.CreateTempSubdirectory("preau-").FullName;
        try
        {
            string file = Path.Combine(folder, "raccourci.lnk");
            Write(program, description, file);
            return File.ReadAllBytes(file);
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    private static void Write(string program, string description, params IReadOnlyList<string> locations)
    {
        const uint inProcess = 1;
        Guid wanted = typeof(IShellLink).GUID;
        Marshal.ThrowExceptionForHR(CoCreateInstance(ShellLink, 0, inProcess, wanted, out nint pointer));
        try
        {
            IShellLink link = (IShellLink)new StrategyBasedComWrappers().GetOrCreateObjectForComInstance(pointer, CreateObjectFlags.None);
            link.SetPath(program);
            link.SetWorkingDirectory(Environment.SystemDirectory); // Jamais le dossier de Préau : Windows le garderait ouvert.
            link.SetDescription(description);
            foreach (string location in locations)
            {
                ((IPersistFile)link).Save(location, true);
            }
        }
        finally
        {
            Marshal.Release(pointer);
        }
    }

    /// <returns>Ceux que Windows tient encore ouverts, à effacer au redémarrage.</returns>
    public static IReadOnlyList<string> Delete() => [.. Locations.Where(l => !Patience.TryDelete(() => File.Delete(l), attempts: 10))];

    [LibraryImport("ole32.dll")]
    private static partial int CoCreateInstance(in Guid classId, nint outer, uint context, in Guid interfaceId, out nint instance);

    /// <summary>L'ordre des méthodes est celui de Windows. Celles qui ne servent pas gardent seulement leur place.</summary>
    [GeneratedComInterface(StringMarshalling = StringMarshalling.Utf16)]
    [Guid("000214F9-0000-0000-C000-000000000046")]
    internal partial interface IShellLink
    {
        void GetPath(nint file, int size, nint data, uint flags);

        void GetIdList(out nint list);

        void SetIdList(nint list);

        void GetDescription(nint text, int size);

        void SetDescription(string text);

        void GetWorkingDirectory(nint folder, int size);

        void SetWorkingDirectory(string folder);

        void GetArguments(nint arguments, int size);

        void SetArguments(string arguments);

        void GetHotkey(out ushort key);

        void SetHotkey(ushort key);

        void GetShowCommand(out int command);

        void SetShowCommand(int command);

        void GetIconLocation(nint file, int size, out int index);

        void SetIconLocation(string file, int index);

        void SetRelativePath(string path, uint reserved);

        void Resolve(nint window, uint flags);

        void SetPath(string file);
    }

    [GeneratedComInterface(StringMarshalling = StringMarshalling.Utf16)]
    [Guid("0000010B-0000-0000-C000-000000000046")]
    internal partial interface IPersistFile
    {
        void GetClassId(out Guid classId);

        [PreserveSig]
        int IsDirty();

        void Load(string file, uint mode);

        void Save(string? file, [MarshalAs(UnmanagedType.Bool)] bool remember);

        void SaveCompleted(string file);

        void GetCurrentFile(out nint file);
    }
}
