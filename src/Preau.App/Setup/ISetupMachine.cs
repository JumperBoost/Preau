using Preau.Core.Link;
using Preau.Windows.Accounts;
using Preau.Windows.Install;

namespace Preau.App.Setup;

/// <summary>Ce que l'installation demande au PC.</summary>
internal interface ISetupMachine
{
    string Version { get; }

    WindowsFacts ReadFacts();

    /// <summary>Les comptes Windows de ce PC : l'un d'eux est sans doute celui de l'élève.</summary>
    IReadOnlyList<WindowsAccount> ListAccounts();

    /// <summary>Cherche sur GitHub une version plus récente que celle de ce fichier d'installation.</summary>
    /// <returns>Null s'il n'y en a pas, ou si GitHub ne répond pas.</returns>
    Task<Version?> FindNewerVersionAsync();

    /// <summary>Range le programme et met en route le service. Lève une erreur s'il ne répond pas.</summary>
    Task InstallProgramAsync();

    Task<Reply> SendAsync(Request request, TimeSpan timeout);

    void Open(string address);

    void OpenManagement();
}
