using Preau.Core.Copies;
using Preau.Core.Link;
using Preau.Core.Locking;
using Preau.Core.Settings;
using Preau.Windows.Accounts;

namespace Preau.App.Desk;

/// <summary>Ce que Gestion et l'espace d'un élève demandent au PC.</summary>
internal interface IDesk
{
    string Version { get; }

    SoftwareList Software { get; }

    Task<Reply> SendAsync(Request request, TimeSpan? timeout = null);

    /// <summary>Les réglages, tels que Gestion vient peut-être de les changer.</summary>
    PreauSettings LoadSettings();

    void SaveSettings(PreauSettings settings);

    Preferences LoadPreferences(string studentId);

    /// <summary>Les comptes Windows de ce PC, sauf celui des contrôles.</summary>
    IReadOnlyList<WindowsAccount> ListAccounts(string examAccount);

    /// <summary>Les logiciels de cette liste sont-ils sur ce PC ?</summary>
    bool IsInstalled(IReadOnlyList<string> paths);

    /// <summary>Les copies de ces élèves, la plus récente d'abord.</summary>
    IReadOnlyList<StoredCopy> ListCopies(IEnumerable<string> studentIds);

    /// <summary>Les identifiants qui ont déjà un dossier de copies, même d'un élève oublié depuis.</summary>
    IReadOnlyList<string> ListStudentFolders();

    /// <summary>Leur corbeille, la dernière copie supprimée d'abord.</summary>
    IReadOnlyList<StoredCopy> ListDeletedCopies(IEnumerable<string> studentIds);

    void OpenCopy(StoredCopy copy);

    Task<IReadOnlyList<UsbKey>> ListKeysAsync();

    Task<DeliveryResult> DeliverAsync(UsbKey key, StoredCopy copy, string studentName);

    /// <returns>Un programme (.exe) ou une extension LibreOffice (.oxt), ou null.</returns>
    Task<string?> ChooseFileAsync();

    /// <returns>Le dossier d'un logiciel, ou null.</returns>
    Task<string?> ChooseFolderAsync();

    /// <summary>Les programmes d'un dossier et de ceux qu'il contient.</summary>
    IReadOnlyList<string> ListPrograms(string folder);

    /// <param name="path">Un programme, ou le dossier d'un logiciel.</param>
    /// <returns>Le premier endroit où l'élève pourrait écrire, donc mettre un autre programme, ou null.</returns>
    string? FindWritable(string path);

    void CopyExtension(string file, string name);

    /// <summary>Écrit le rapport de panne à l'endroit choisi, puis le montre dans l'Explorateur.</summary>
    /// <returns>Faux si l'administrateur n'a pas choisi d'endroit.</returns>
    Task<bool> SaveReportAsync(PreauSettings settings);

    Task OpenPageAsync(Uri address);

    /// <summary>Ouvre l'aide livrée avec Préau dans le navigateur, sans Internet.</summary>
    /// <param name="address">Écrite par <see cref="HelpAddress"/>.</param>
    Task OpenHelpAsync(string address);

    /// <summary>Lance la version déjà téléchargée et ferme Gestion, qui se rouvrira ensuite.</summary>
    void StartUpdate();

    void StartRemoval();

    /// <summary>Ouvre Gestion en demandant à Windows les droits d'un administrateur.</summary>
    /// <returns>Faux si la personne a refusé.</returns>
    bool StartManagement();

    /// <summary>Montre l'écran de connexion, sans fermer la session en cours.</summary>
    void ShowSignIn();
}
