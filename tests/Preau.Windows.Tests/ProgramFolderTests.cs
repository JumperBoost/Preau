using System.Diagnostics;
using Preau.Windows.Install;

namespace Preau.Windows.Tests;

public sealed class ProgramFolderTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("preau-").FullName;
    private readonly string _program;

    public ProgramFolderTests()
    {
        _program = Path.Combine(_root, "Preau");
        Directory.CreateDirectory(Path.Combine(_program, "images"));
        File.WriteAllText(Path.Combine(_program, "a.txt"), "a");
        File.WriteAllText(Path.Combine(_program, "b.txt"), "b");
        File.WriteAllText(Path.Combine(_program, "images", "a.txt"), "c");
    }

    public void Dispose() => Directory.Delete(_root, recursive: true);

    [WindowsFact]
    public void A_folder_held_by_another_program_is_emptied_and_waits_for_a_restart()
    {
        using Process holder = Process.Start(new ProcessStartInfo("cmd.exe", "/k") { WorkingDirectory = _program, RedirectStandardInput = true })!;
        try
        {
            Assert.Equal([_program], new ProgramFolder(_program).DeleteWhileRunning());
            Assert.Empty(Directory.EnumerateFileSystemEntries(_program));
        }
        finally
        {
            holder.Kill();
            holder.WaitForExit();
        }

        Assert.Empty(new ProgramFolder(_program).DeleteWhileRunning());
        Assert.False(Directory.Exists(_program));
    }

    [WindowsFact]
    public void When_a_file_resists_the_whole_program_stays()
    {
        using (File.Open(Path.Combine(_program, "b.txt"), FileMode.Open, FileAccess.Read, FileShare.None))
        {
            Assert.ThrowsAny<IOException>(() => new ProgramFolder(_program).DeleteWhileRunning());
        }

        Assert.Equal("a", File.ReadAllText(Path.Combine(_program, "a.txt")));
        Assert.Equal("b", File.ReadAllText(Path.Combine(_program, "b.txt")));
        Assert.Equal("c", File.ReadAllText(Path.Combine(_program, "images", "a.txt")));
    }
}
