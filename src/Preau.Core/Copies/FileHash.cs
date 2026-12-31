using System.Runtime.InteropServices;
using System.Security.Cryptography;
using Microsoft.Win32.SafeHandles;

namespace Preau.Core.Copies;

public static class FileHash
{
    private const int BufferSize = 1 << 20;
    private const int SectorAlignment = 4096;

    // FILE_FLAG_NO_BUFFERING : Windows relit le support lui-même, pas sa mémoire.
    private const FileOptions NoBuffering = (FileOptions)0x20000000;

    /// <summary>Empreinte d'un fichier, même s'il est ouvert dans LibreOffice.</summary>
    public static byte[] Compute(string path)
    {
        using FileStream stream = OpenShared(path);
        return Compute(stream);
    }

    public static byte[] Compute(Stream stream) => SHA256.HashData(stream);

    /// <summary>
    /// Empreinte relue sur le support. Sans cela, Windows répondrait avec la copie qu'il garde
    /// en mémoire, et une clé défectueuse passerait pour bonne.
    /// </summary>
    public static unsafe byte[] ComputeFromMedia(string path)
    {
        FileOptions options = OperatingSystem.IsWindows() ? NoBuffering : FileOptions.None;
        using SafeFileHandle handle = File.OpenHandle(path, FileMode.Open, FileAccess.Read, FileShare.Read, options);
        using IncrementalHash hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        void* memory = NativeMemory.AlignedAlloc(BufferSize, SectorAlignment);
        try
        {
            Span<byte> buffer = new(memory, BufferSize);
            long offset = 0;
            int read;
            while ((read = RandomAccess.Read(handle, buffer, offset)) > 0)
            {
                hash.AppendData(buffer[..read]);
                offset += read;
                if (read < BufferSize)
                {
                    break;
                }
            }
        }
        finally
        {
            NativeMemory.AlignedFree(memory);
        }

        return hash.GetHashAndReset();
    }

    internal static FileStream OpenShared(string path) =>
        new(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
}
