using System.Diagnostics;
using Avalonia.Controls;
using Avalonia.Input.Platform;
using Preau.Core;
using Preau.Core.Copies;
using Preau.Core.Link;
using Preau.Core.Settings;
using Preau.Core.Storage;
using Preau.Windows.Install;

namespace Preau.App.Removal;

internal sealed class RemovalMachine(PreauPaths paths, Func<TopLevel?> window) : IRemovalMachine
{
    /// <summary>Rouvrir les dossiers d'un disque bien rempli demande quelques minutes.</summary>
    private static readonly TimeSpan UndoTimeout = TimeSpan.FromMinutes(15);

    private readonly LinkClient _link = new();
    private readonly PreauInstaller _installer = new(paths);
    private readonly CopyLibrary _copies = new(paths, TimeProvider.System);

    /// <summary>Même retirés, même inconnus : aucune copie ne doit être oubliée.</summary>
    private IReadOnlyList<Student> Students
    {
        get
        {
            PreauSettings? settings = new JsonStore<PreauSettings>(paths.Settings, PreauJsonContext.Default.PreauSettings).Read();
            return [.. _copies.ListStudents().Select(id => settings?.FindStudent(id) ?? new Student { Id = id })];
        }
    }

    public int CountCopies()
    {
        _ = DataUpgrade.Run(paths); // Si le service n'a pas pu ranger les copies de la version 0.1.0.
        return _copies.List(_copies.Owners).Count;
    }

    public int CountDeletedCopies() => _copies.ListDeleted().Count;

    public Task<string> KeepCopiesAsync() => Task.Run(() =>
        CopyExport.Run(_copies, Students, Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments)));

    public async Task EnsureServiceAsync()
    {
        if (!(await _link.SendAsync(new Request { Kind = RequestKind.Status })).Ok)
        {
            await Task.Run(_installer.InstallServiceAsync);
        }
    }

    public Task<Reply> UndoAsync(UndoStep step) =>
        _link.SendAsync(new Request { Kind = RequestKind.Undo, Step = step }, UndoTimeout);

    public Task RemoveProgramAsync() => Task.Run(_installer.Remove);

    public void OpenFolder(string path) => Process.Start(new ProcessStartInfo(path) { UseShellExecute = true })?.Dispose();

    public Task CopyTextAsync(string text) => window()?.Clipboard?.SetTextAsync(text) ?? Task.CompletedTask;

    public void Restart() =>
        Process.Start(new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "shutdown.exe"), "/r /t 0") { CreateNoWindow = true })?.Dispose();
}
