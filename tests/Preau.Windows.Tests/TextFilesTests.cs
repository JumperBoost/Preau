using System.Runtime.InteropServices;
using Preau.Windows.Sessions;

namespace Preau.Windows.Tests;

public sealed partial class TextFilesTests
{
    [WindowsFact]
    public void A_text_file_opens_with_the_old_notepad()
    {
        TextFiles.UseOldNotepad();
        char[] program = new char[260];
        int length = program.Length;
        const int executable = 2;
        Assert.Equal(0, FindAssociation(0, executable, ".txt", null, program, ref length));
        Assert.Equal(Path.Combine(Environment.SystemDirectory, "notepad.exe"), new string(program, 0, length - 1), ignoreCase: true);
    }

    [LibraryImport("shlwapi.dll", EntryPoint = "AssocQueryStringW", StringMarshalling = StringMarshalling.Utf16)]
    private static partial int FindAssociation(int flags, int wanted, string extension, string? verb, [Out] char[] value, ref int length);
}
