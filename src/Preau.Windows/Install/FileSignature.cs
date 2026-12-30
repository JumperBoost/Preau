using System.Runtime.InteropServices;
using System.Security.Cryptography.X509Certificates;

namespace Preau.Windows.Install;

/// <summary>Vérifie la signature d'un programme téléchargé, comme le fait Windows, et qui l'a signé.</summary>
public static unsafe partial class FileSignature
{
    private static readonly Guid VerifyFile = new("00aac56b-cd44-11d0-8cc2-00c04fc295ee");

    public static bool IsSignedBy(string path, string organization)
    {
        fixed (char* pathPointer = path)
        {
            TrustFile file = new() { Size = (uint)sizeof(TrustFile), Path = pathPointer };
            TrustData data = new() { Size = (uint)sizeof(TrustData), NoUi = 2, Choice = 1, File = &file };
            Guid action = VerifyFile;
            if (WinVerifyTrust(-1, &action, &data) != 0)
            {
                return false;
            }
        }

#pragma warning disable SYSLIB0057 // Le remplaçant ne lit pas la signature d'un programme.
        using X509Certificate signer = X509Certificate.CreateFromSignedFile(path);
#pragma warning restore SYSLIB0057
        return new X500DistinguishedName(signer.GetRawCertData().Length > 0 ? signer.Subject : "")
            .EnumerateRelativeDistinguishedNames()
            .Any(part => part.GetSingleElementType().Value == "2.5.4.10" && part.GetSingleElementValue() == organization);
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct TrustFile
    {
        public uint Size;
        public char* Path;
        public nint Handle;
        public Guid* Subject;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct TrustData
    {
        public uint Size;
        public nint PolicyCallback;
        public nint SipClient;
        public uint NoUi;
        public uint Revocation;
        public uint Choice;
        public TrustFile* File;
        public uint StateAction;
        public nint State;
        public char* Url;
        public uint Flags;
        public uint Context;
        public nint SignatureSettings;
    }

    [LibraryImport("wintrust.dll")]
    private static partial int WinVerifyTrust(nint window, Guid* action, TrustData* data);
}
