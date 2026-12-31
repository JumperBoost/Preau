using Preau.Core.Copies;
using Preau.Core.Link;
using Preau.Core.Settings;

namespace Preau.App.Exam;

/// <summary>Ce que LibreOffice a enregistré, et où sont les PDF.</summary>
/// <param name="IsComplete">Faux si un document ouvert n'est peut-être pas enregistré.</param>
internal sealed record SavedWork(IReadOnlyList<WorkFile> Files, IReadOnlyList<WorkFile> Pdfs, bool IsComplete = true);

/// <summary>Ce dont les écrans du contrôle ont besoin autour d'eux : service, LibreOffice, clé, batterie.</summary>
internal interface IExamDesk
{
    Task<Reply> SendAsync(Request request);

    /// <summary>Faux si LibreOffice n'est pas installé : aucune feuille ne peut s'ouvrir.</summary>
    bool HasOffice { get; }

    /// <summary>Retire ce que Windows ajoute à un compte neuf, ou après une grande mise à jour.</summary>
    Task PrepareSessionAsync();

    /// <summary>Garde les fichiers .txt dans l'ancien Bloc-notes, et les images dans Edge. Presque rien à faire si c'est déjà le cas.</summary>
    Task KeepFileTypesAsync();

    /// <summary>La police, le thème et le chronomètre de cet élève.</summary>
    Preferences LoadPreferences(string studentId);

    /// <summary>Met en place le LibreOffice du mode choisi.</summary>
    Task PrepareOfficeAsync(ExamMode mode);

    /// <summary>Ouvre la copie en cours, ou une feuille vierge, et attend qu'elle soit à l'écran.</summary>
    Task OpenSheetAsync();

    /// <summary>Fait enregistrer ce qui a changé, pendant que l'élève écrit.</summary>
    /// <returns>Faux si LibreOffice n'a pas répondu, ou s'il n'a pas pu tout enregistrer.</returns>
    Task<bool> SaveChangedAsync();

    /// <summary>Fait enregistrer tous les documents ouverts, avec leur PDF.</summary>
    Task<SavedWork> SaveAllAsync(DateTimeOffset start);

    /// <summary>Une fenêtre qui annonce un texte pas encore enregistré, comme le Bloc-notes. Fermer la session le perdrait.</summary>
    /// <returns>Son titre, ou null.</returns>
    Task<string?> FindUnsavedAsync();

    Task<IReadOnlyList<UsbKey>> ListKeysAsync();

    Task<DeliveryResult> DeliverAsync(UsbKey key, string studentName, DateTimeOffset start, SavedWork work);

    /// <summary>Ramène au Bureau une fenêtre de l'Explorateur qui montre un endroit interdit.</summary>
    /// <returns>Vrai si une fenêtre a été ramenée.</returns>
    Task<bool> KeepExplorerInPlaceAsync();

    /// <summary>Charge de la batterie, ou null si le PC est branché.</summary>
    int? ReadBattery();
}
