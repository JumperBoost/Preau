using System.Security.AccessControl;
using System.Security.Principal;
using Preau.Windows.Install;

namespace Preau.Windows.Tests;

/// <summary>Un logiciel permis par son dossier ne doit pas laisser l'élève y poser le sien.</summary>
public sealed class ProgramRightsTests : IDisposable
{
    private readonly DirectoryInfo _software = Directory.CreateDirectory(
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), $"Essai Preau {Guid.NewGuid():N}"));

    private readonly string _program;
    private readonly DirectoryInfo _logs;

    public ProgramRightsTests()
    {
        _program = Path.Combine(_software.FullName, "logiciel.exe");
        File.WriteAllText(_program, "");
        _logs = _software.CreateSubdirectory("Journaux");
    }

    public void Dispose() => _software.Delete(recursive: true);

    [WindowsFact]
    public void A_software_installed_the_usual_way_is_closed_to_students()
    {
        Assert.Null(ProgramRights.FindWritable(_software.FullName));
        Assert.Null(ProgramRights.FindWritable(_program));
        Assert.Null(ProgramRights.FindWritable(Path.Combine(Environment.SystemDirectory, "notepad.exe")));
    }

    [WindowsFact]
    public void A_folder_where_everyone_can_write_is_found()
    {
        DirectorySecurity rights = _logs.GetAccessControl();
        rights.AddAccessRule(new FileSystemAccessRule(
            new SecurityIdentifier(WellKnownSidType.BuiltinUsersSid, null), FileSystemRights.Modify,
            InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit, PropagationFlags.None, AccessControlType.Allow));
        _logs.SetAccessControl(rights);

        Assert.Equal(_logs.FullName, ProgramRights.FindWritable(_software.FullName));
        Assert.Null(ProgramRights.FindWritable(_program)); // Le programme seul reste hors d'atteinte.
    }

    [WindowsFact]
    public void A_program_that_can_be_replaced_is_found()
    {
        FileInfo program = new(_program);
        FileSecurity rights = program.GetAccessControl();
        rights.AddAccessRule(new FileSystemAccessRule(new SecurityIdentifier(WellKnownSidType.WorldSid, null), FileSystemRights.Write, AccessControlType.Allow));
        program.SetAccessControl(rights);

        Assert.Equal(_program, ProgramRights.FindWritable(_program));
    }
}
