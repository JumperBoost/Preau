using System.Diagnostics;
using Preau.Core;
using Preau.Core.Link;
using Preau.Windows.Install;

namespace Preau.App.Setup;

internal sealed class SetupMachine(PreauPaths paths) : ISetupMachine
{
    private readonly LinkClient _link = new();
    private readonly PreauInstaller _installer = new(paths);

    public WindowsFacts ReadFacts() => WindowsFacts.Read();

    public Task InstallServiceAsync() => Task.Run(_installer.InstallServiceAsync);

    public Task<Reply> SendAsync(Request request, TimeSpan timeout) => _link.SendAsync(request, timeout);

    public void Open(string address) => Process.Start(new ProcessStartInfo(address) { UseShellExecute = true })?.Dispose();

    public void OpenManagement() => Process.Start(new ProcessStartInfo(paths.App, PreauInstaller.ManagementArgument))?.Dispose();

    public void Abandon() => _installer.Remove();
}
