using System.ComponentModel;
using System.Net.Sockets;
using System.Security.AccessControl;
using System.Security.Principal;
using Microsoft.Win32;
using Preau.Core.Aids;
using Preau.Core.Changes;
using Preau.Core.Locking;
using Preau.Core.Settings;
using Preau.Windows.Accounts;
using Preau.Windows.Filter;
using Preau.Windows.Host;
using Preau.Windows.Install;
using Preau.Windows.Network;
using Preau.Windows.Services;

namespace Preau.Windows.Tests;

/// <summary>
/// Change vraiment Windows : à lancer sur une machine jetable, avec les droits du système (voir outils/essai-windows.ps1).
/// </summary>
public sealed class BlockingTests(ITestOutputHelper output) : IDisposable
{
    private const string ExamName = "PreauEssai";
    private const string OtherName = "PreauAutre";
    private const string FilterKey = @"SOFTWARE\Policies\Microsoft\Windows\SrpV2";

    private static readonly string System32 = Environment.GetFolderPath(Environment.SpecialFolder.System);
    private static readonly string Cmd = Path.Combine(System32, "cmd.exe");
    private static readonly string Magnifier = Path.Combine(System32, "Magnify.exe");
    private static readonly string Edge =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), @"Microsoft\Edge\Application\msedge.exe");

    private readonly string _folder = Directory.CreateTempSubdirectory("preau-").FullName;

    public void Dispose()
    {
        if (File.Exists(JournalPath))
        {
            new ChangeJournal(JournalPath).Revert(new SystemReverter());
        }

        Directory.Delete(_folder, recursive: true);
    }

    private string JournalPath => Path.Combine(_folder, "windows.json");

    [WindowsFact]
    public void Filter_applies_to_the_exam_account_only_and_leaves_nothing_behind()
    {
        uint serviceStart = WindowsServices.GetStart("AppIDSvc");
        ChangeJournal journal = new(JournalPath);
        string sid = ExamAccount.Create(ExamName, "Essai", journal);
        ExamAccount.Create(OtherName, "Essai", journal);
        Assert.DoesNotContain("NewMenu", ExamProfile.Prepare(sid));
        Assert.DoesNotContain("NewMenu", ExamProfile.Prepare(sid)); // Refait à chaque contrôle.
        string profile = ExamAccount.FindProfile(sid)!;
        Assert.True(Directory.Exists(profile));

        string downloaded = Path.Combine(Environment.GetEnvironmentVariable("PUBLIC")!, "outil.exe");
        File.Copy(Path.Combine(System32, "whoami.exe"), downloaded, overwrite: true);
        string geoGebra = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), "GeoGebra 5.99");
        string java = Path.Combine(Directory.CreateDirectory(Path.Combine(geoGebra, @"jre\bin")).FullName, "javaw.exe");
        string tool = Path.Combine(geoGebra, "outil.exe");
        File.Copy(Path.Combine(System32, "whoami.exe"), java, overwrite: true);
        File.Copy(Path.Combine(System32, "whoami.exe"), tool, overwrite: true);
        Assert.Equal(java, HealthChecker.FindProgram(["%ProgramFiles(x86)%/GeoGebra 5*/jre/bin/javaw.exe"]), ignoreCase: true);
        using FilterProbe exam = new(ExamName);
        using FilterProbe other = new(OtherName);
        Assert.Equal(ProbeResult.Allowed, exam.Test(Cmd));

        Apply(sid, "controle", journal, AidIds.GeoGebra);
        Measure("filtre posé", () => exam.WaitFor(Cmd, ProbeResult.Blocked, TimeSpan.FromSeconds(60)));

        Assert.Equal(ProbeResult.Allowed, exam.Test(java));
        Assert.Equal(ProbeResult.Blocked, exam.Test(tool));
        Assert.Equal(ProbeResult.Blocked, exam.Test(downloaded));
        Assert.Equal(ProbeResult.Blocked, exam.Test(Path.Combine(System32, @"WindowsPowerShell\v1.0\powershell.exe")));
        Assert.True(exam.Test(Path.Combine(System32, "osk.exe")) == ProbeResult.Allowed, $"Clavier visuel : erreur {exam.LastError}");
        Assert.Equal(ProbeResult.Allowed, exam.Test(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe")));
        Assert.Equal(ProbeResult.Allowed, exam.Test(Magnifier));
        Assert.Equal(ProbeResult.Allowed, exam.Test(Edge));
        Assert.Equal(ProbeResult.Allowed, other.Test(Cmd));
        Assert.Equal(ProbeResult.Allowed, other.Test(downloaded));

        Apply(sid, "sans-correcteur", journal);
        Measure("changement de mode", () => exam.WaitFor(Magnifier, ProbeResult.Blocked, TimeSpan.FromSeconds(60)));
        Assert.Equal(ProbeResult.Blocked, exam.Test(Edge));
        Assert.Equal(ProbeResult.Blocked, exam.Test(java));
        Assert.Equal(ProbeResult.Allowed, other.Test(Magnifier));

        // Plusieurs fois de suite : Windows relit les règles de son côté, et une lecture pourrait en gêner une autre.
        for (int i = 1; i <= 4; i++)
        {
            Apply(sid, "controle", journal);
            Measure($"retour au premier mode {i}", () => exam.WaitFor(Magnifier, ProbeResult.Allowed, TimeSpan.FromSeconds(20)));
            SoftwareFilter.Remove();
            Measure($"filtre retiré {i}", () => exam.WaitFor(Cmd, ProbeResult.Allowed, TimeSpan.FromSeconds(20)));
            Apply(sid, "sans-correcteur", journal);
            Measure($"filtre reposé {i}", () => exam.WaitFor(Magnifier, ProbeResult.Blocked, TimeSpan.FromSeconds(20)));
        }

        foreach (SystemChange change in journal.Changes)
        {
            output.WriteLine($"{change.Kind} {change.Target} {change.Name} avant : {change.Previous ?? "rien"}");
        }

        // Sans le compte, plus personne à essayer : le filtre est donc retiré d'abord, seul.
        SystemReverter reverter = new();
        List<RevertFailure> failures = [.. journal.Revert(reverter, c => c.Kind != ChangeKind.Account)];
        Measure("filtre retiré", () => exam.WaitFor(Cmd, ProbeResult.Allowed, TimeSpan.FromSeconds(60)));
        failures.AddRange(journal.Revert(reverter));

        Assert.True(failures.Count == 0, string.Join("\n", failures.Select(f => $"{f.Change.Kind} {f.Change.Target} : {f.Reason}")));
        Assert.False(ExamAccount.Exists(ExamName));
        Assert.False(ExamAccount.Exists(OtherName));
        Assert.False(Directory.Exists(profile));
        Assert.Equal(serviceStart, WindowsServices.GetStart("AppIDSvc"));
        using RegistryKey? key = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(FilterKey);
        Assert.Null(key);
        File.Delete(downloaded);
        Directory.Delete(geoGebra, recursive: true);
    }

    /// <summary>Le service n'a pas de Bureau : Windows doit quand même lui fabriquer un raccourci.</summary>
    [WindowsFact]
    public void The_service_builds_a_shortcut()
    {
        string file = Path.Combine(_folder, "Loupe.lnk");
        File.WriteAllBytes(file, Shortcuts.Build(Magnifier, "Agrandir"));
        dynamic shell = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell")!)!;
        Assert.Equal(Magnifier, (string)shell.CreateShortcut(file).TargetPath, ignoreCase: true);
    }

    [WindowsFact]
    public void Exam_account_has_no_internet_and_other_accounts_do()
    {
        ChangeJournal journal = new(JournalPath);
        string sid = ExamAccount.Create(ExamName, "Essai", journal);
        using var token = AccountToken.Open(ExamName);
        SocketError Exam(string host, int port) => WindowsIdentity.RunImpersonated(token, () => Connect(host, port));

        Assert.Equal(SocketError.Success, Exam("github.com", 443));
        using TcpListener local = new(System.Net.IPAddress.Loopback, 0);
        local.Start();
        int localPort = ((System.Net.IPEndPoint)local.LocalEndpoint).Port;

        using (new UserTrafficBlock(sid))
        {
            Assert.Equal(SocketError.AccessDenied, Exam("github.com", 443));
            Assert.Equal(SocketError.Success, Exam("127.0.0.1", localPort));
            Assert.Equal(SocketError.Success, Connect("github.com", 443));
        }

        Assert.Equal(SocketError.Success, Exam("github.com", 443));
    }

    [WindowsFact]
    public void Notes_prepared_on_the_disk_stay_closed()
    {
        ChangeJournal journal = new(JournalPath);
        string sid = ExamAccount.Create(ExamName, "Essai", journal);
        using var token = AccountToken.Open(ExamName);
        string root = Path.GetPathRoot(Environment.SystemDirectory)!;
        string[] Rights() =>
        [
            .. new DirectoryInfo(root).GetAccessControl().GetAccessRules(true, true, typeof(SecurityIdentifier)).Cast<FileSystemAccessRule>()
                .Select(r => $"{r.IdentityReference} {r.AccessControlType} {r.FileSystemRights} {r.InheritanceFlags} {r.PropagationFlags}").Order(),
        ];
        string? Read(string file) => WindowsIdentity.RunImpersonated(token, () =>
        {
            try
            {
                return File.ReadAllText(file);
            }
            catch (UnauthorizedAccessException)
            {
                return null;
            }
        });

        string[] before = Rights();
        DirectoryInfo old = Directory.CreateDirectory(Path.Combine(root, "PreauAvant"));
        DirectoryInfo late = new(Path.Combine(root, "PreauApres"));
        string hidden = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "preau-cours.txt");
        string figure = Path.ChangeExtension(hidden, ".ggb"); // GeoGebra a sa propre fenêtre « Ouvrir ».

        // Windows ne le montre qu'à une vraie session : ici, seul le refus se lit.
        string shared = Environment.GetFolderPath(Environment.SpecialFolder.CommonDesktopDirectory);
        try
        {
            ExamAccount.Create(OtherName, "Essai", journal);
            using var pupil = AccountToken.Open(OtherName);
            WindowsIdentity.RunImpersonated(pupil, () => File.WriteAllText(hidden, "cours"));
            WindowsIdentity.RunImpersonated(pupil, () => File.WriteAllText(figure, "cours"));
            Assert.Equal("cours", Read(hidden));
            Assert.Equal("cours", Read(figure));

            string oldNote = Path.Combine(old.CreateSubdirectory("Cours").FullName, "note.txt");
            File.WriteAllText(oldNote, "cours");
            Assert.Equal("cours", Read(oldNote));
            Assert.False(ClosedPlaces.IsClosed(sid, shared));

            Assert.Contains(root, ClosedPlaces.List());
            foreach (string place in ClosedPlaces.List())
            {
                Measure($"{place} fermé", () =>
                {
                    journal.Record(new SystemChange { Kind = ChangeKind.ClosedPlace, Target = sid, Name = place });
                    ClosedPlaces.Close(sid, place);
                    return true;
                });
            }

            late.Create();
            string lateNote = Path.Combine(late.FullName, "note.txt");
            File.WriteAllText(lateNote, "cours");
            Assert.Null(Read(oldNote));
            Assert.Null(Read(lateNote));
            Assert.Null(Read(hidden));
            Assert.Null(Read(figure));
            Assert.True(ClosedPlaces.IsClosed(sid, shared));
            Assert.Equal("cours", WindowsIdentity.RunImpersonated(pupil, () => File.ReadAllText(hidden)));

            // Le reste marche comme avant : Windows, Program Files, le menu Démarrer et ses propres fichiers.
            Assert.NotNull(Read(Path.Combine(System32, @"drivers\etc\hosts")));
            Assert.NotNull(Read(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonStartMenu), "desktop.ini")));
            string own = Path.Combine(ExamAccount.FindProfile(sid)!, "Desktop", "essai.txt");
            WindowsIdentity.RunImpersonated(token, () => File.WriteAllText(own, "copie"));
            Assert.Equal("copie", Read(own));
            Assert.True(WindowsIdentity.RunImpersonated(token, () => Directory.EnumerateFileSystemEntries(Path.GetDirectoryName(Edge)!).Any()));
            Assert.True(WindowsIdentity.RunImpersonated(token, () => Directory.EnumerateFileSystemEntries(root).Any()));

            Measure("tout rouvert", () => journal.Revert(new SystemReverter(), c => c.Kind == ChangeKind.ClosedPlace).Count == 0);
            Assert.Equal("cours", Read(hidden));
            Assert.Equal("cours", Read(oldNote));
            Assert.False(ClosedPlaces.IsClosed(sid, shared));
            Assert.Equal(before, Rights());
        }
        finally
        {
            File.Delete(hidden);
            File.Delete(figure);
            old.Delete(recursive: true);
            if (late.Exists)
            {
                late.Delete(recursive: true);
            }
        }
    }

    [WindowsFact]
    public void Network_adapters_go_off_and_come_back()
    {
        string state = Path.Combine(_folder, "reseau.json");
        string[] before = [.. NetworkAdapters.List().Where(NetworkAdapters.IsEnabled)];
        output.WriteLine(string.Join("\n", before));
        Assert.NotEmpty(before);
        NetworkAdapters adapters = new(state);
        IReadOnlyList<string> refused;
        string[] during;
        try
        {
            refused = adapters.Cut();
            during = [.. before.Where(NetworkAdapters.IsEnabled)];
            Assert.True(adapters.IsCut);
        }
        finally
        {
            // Une nouvelle instance : comme après une panne du service, seul le fichier sait quoi rallumer.
            Assert.Empty(new NetworkAdapters(state).Restore());
        }

        Assert.Empty(refused);
        Assert.Empty(during);
        Assert.All(before, d => Assert.True(NetworkAdapters.IsEnabled(d)));
        Assert.False(adapters.IsCut);
    }

    [WindowsFact]
    public void Existing_account_is_never_taken_over()
    {
        ChangeJournal journal = new(JournalPath);
        ExamAccount.Create(ExamName, "Essai", journal);

        Assert.Throws<InvalidOperationException>(() => ExamAccount.Create(ExamName, "Essai", journal));
    }

    private void Apply(string sid, string mode, ChangeJournal journal, params string[] added)
    {
        long start = Environment.TickCount64;
        SoftwareFilter.Apply(
            FilterPolicy.Build(
                sid,
                SoftwareList.LoadBuiltin(),
                AidCatalog.LoadBuiltin(),
                [.. PreauSettings.DefaultModes.Single(m => m.Id == mode).Aids, .. added]),
            journal);
        output.WriteLine($"règles du mode {mode} relues en {(Environment.TickCount64 - start) / 1000.0:0.0} s");
    }

    private void Measure(string what, Func<bool> action)
    {
        long start = Environment.TickCount64;
        bool success = action();
        output.WriteLine($"{what} : {(success ? "oui" : "non")} après {(Environment.TickCount64 - start) / 1000.0:0.0} s");
        Assert.True(success, what);
    }

    private static SocketError Connect(string host, int port)
    {
        try
        {
            using TcpClient client = new();
            return client.ConnectAsync(host, port).Wait(TimeSpan.FromSeconds(10)) ? SocketError.Success : SocketError.TimedOut;
        }
        catch (AggregateException e) when (e.InnerException is SocketException socket)
        {
            return socket.SocketErrorCode;
        }
        catch (Win32Exception e)
        {
            return (SocketError)e.NativeErrorCode;
        }
    }
}
