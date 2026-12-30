using Preau.Core.Copies;
using Preau.Core.Link;
using Preau.Core.Locking;
using Preau.Core.Settings;

namespace Preau.App.Desk;

/// <summary>Ce que Gestion et l'accès de l'élève demandent au PC.</summary>
internal interface IDesk
{
    string Version { get; }

    SoftwareList Software { get; }

    Task<Reply> SendAsync(Request request, TimeSpan? timeout = null);

    /// <summary>Les logiciels de cette liste sont-ils sur ce PC ?</summary>
    bool IsInstalled(IReadOnlyList<string> paths);

    IReadOnlyList<StoredCopy> ListCopies();

    void OpenCopy(string folder);

    void OpenAllCopies();

    UsbKey? FindKey();

    Task<DeliveryResult> DeliverAsync(UsbKey key, StoredCopy copy, string studentName);

    void SaveSettings(PreauSettings settings);

    /// <returns>Un programme (.exe) ou une extension LibreOffice (.oxt), ou null.</returns>
    Task<string?> ChooseFileAsync(bool withExtensions);

    void CopyExtension(string file, string name);

    Task CopyTextAsync(string text);

    /// <summary>Lance la version déjà téléchargée et ferme Gestion, qui se rouvrira ensuite.</summary>
    void StartUpdate();

    void StartRemoval();

    /// <summary>Ouvre Gestion en demandant à Windows les droits d'un administrateur.</summary>
    void StartManagement();

    /// <summary>Montre l'écran de connexion, sans fermer la session en cours.</summary>
    void ShowSignIn();
}
