using System.Diagnostics;
using Preau.Core;
using Preau.Core.Link;
using Preau.Core.Updates;
using Preau.Windows.Accounts;
using Preau.Windows.Host;
using Preau.Windows.Install;

namespace Preau.App.Setup;

internal sealed class SetupMachine(PreauPaths paths) : ISetupMachine
{
    private static readonly TimeSpan SearchTimeout = TimeSpan.FromSeconds(10);

    private readonly LinkClient _link = new();
    private readonly PreauInstaller _installer = new(paths);

    public string Version => HealthChecker.PreauVersion;

    public WindowsFacts ReadFacts() => WindowsFacts.Read(paths);

    public IReadOnlyList<WindowsAccount> ListAccounts() => WindowsAccounts.List(examSid: null); // Pas encore de compte de contrôle.

    public async Task<Version?> FindNewerVersionAsync()
    {
        using HttpClient http = new() { Timeout = SearchTimeout };
        http.DefaultRequestHeaders.UserAgent.ParseAdd("Preau");
        return await new Updater(http, paths, TrustedKeys.Current, TimeProvider.System).FindNewerAsync(System.Version.Parse(Version));
    }

    /// <summary>L'installation tourne depuis un dossier provisoire, effacé quand elle se ferme : le programme en est une copie.</summary>
    public Task InstallProgramAsync() => Task.Run(async () =>
    {
        string source = Path.TrimEndingDirectorySeparator(AppContext.BaseDirectory);
        if (!source.Equals(paths.Program, StringComparison.OrdinalIgnoreCase))
        {
            await _installer.PutProgramAsync(folder => folder.CopyFrom(source));
        }

        await _installer.InstallServiceAsync();
    });

    public Task<Reply> SendAsync(Request request, TimeSpan timeout) => _link.SendAsync(request, timeout);

    public void Open(string address) => Process.Start(new ProcessStartInfo(address) { UseShellExecute = true })?.Dispose();

    public void OpenManagement() => Process.Start(new ProcessStartInfo(paths.App, PreauInstaller.ManagementArgument))?.Dispose();
}
