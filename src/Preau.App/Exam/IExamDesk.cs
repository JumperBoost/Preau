using Preau.Core.Copies;
using Preau.Core.Link;
using Preau.Core.Settings;

namespace Preau.App.Exam;

/// <summary>Une clé USB branchée.</summary>
internal sealed record UsbKey(string Root);

/// <summary>Ce que LibreOffice a enregistré, et où sont les PDF.</summary>
internal sealed record SavedWork(IReadOnlyList<WorkFile> Files, IReadOnlyList<WorkFile> Pdfs);

/// <summary>Ce dont les écrans du contrôle ont besoin autour d'eux : service, LibreOffice, clé, batterie.</summary>
internal interface IExamDesk
{
    Task<Reply> SendAsync(Request request);

    /// <summary>Met en place le LibreOffice du mode choisi.</summary>
    Task PrepareOfficeAsync(ExamMode mode);

    /// <summary>Ouvre la copie en cours, ou une feuille vierge, et attend qu'elle soit à l'écran.</summary>
    Task OpenSheetAsync();

    /// <summary>Fait enregistrer tous les documents ouverts, avec leur PDF.</summary>
    Task<SavedWork> SaveAllAsync(DateTimeOffset start);

    UsbKey? FindKey();

    Task<DeliveryResult> DeliverAsync(UsbKey key, DateTimeOffset start, SavedWork work);

    /// <summary>Charge de la batterie, ou null si le PC est branché.</summary>
    int? ReadBattery();
}
