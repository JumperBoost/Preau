using Preau.Core.Link;
using Preau.Windows.Install;

namespace Preau.App.Setup;

/// <summary>Ce que l'installation demande au PC.</summary>
internal interface ISetupMachine
{
    WindowsFacts ReadFacts();

    /// <summary>Met en route le service. Lève une erreur s'il ne répond pas.</summary>
    Task InstallServiceAsync();

    Task<Reply> SendAsync(Request request, TimeSpan timeout);

    void Open(string address);

    void OpenManagement();

    /// <summary>L'installation est abandonnée avant d'avoir changé Windows : le programme s'efface.</summary>
    void Abandon();
}
