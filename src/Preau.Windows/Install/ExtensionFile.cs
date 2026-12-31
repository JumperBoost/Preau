using System.IO.Compression;
using Preau.Core;
using Preau.Core.Aids;
using Preau.Core.LibreOffice;

namespace Preau.Windows.Install;

/// <summary>Range une extension de LibreOffice (.oxt) avec les autres aides.</summary>
public static class ExtensionFile
{
    public static void Put(PreauPaths paths, Aid aid, string file)
    {
        Check(file);
        string waiting = Path.Combine(paths.Extensions, aid.ExtensionNames[0] + ".nouveau");
        File.Copy(file, waiting, overwrite: true); // L'ancienne reste tant que la nouvelle n'est pas arrivée.
        while (ProfileBuilder.FindExtension(paths.Extensions, aid) is { } old)
        {
            File.Delete(old);
        }

        File.Move(waiting, Path.Combine(paths.Extensions, aid.ExtensionNames[0] + ".oxt"));
    }

    private static void Check(string file)
    {
        try
        {
            using ZipArchive archive = ZipFile.OpenRead(file);
            if (archive.GetEntry("META-INF/manifest.xml") is not null)
            {
                return;
            }
        }
        catch (InvalidDataException)
        {
            // Pas une archive : même message.
        }

        throw new InvalidDataException("Ce fichier n'est pas une extension de LibreOffice.");
    }
}
