using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Preau.App.Sheets;
using Preau.Core.Link;
using Preau.Core.Updates;

namespace Preau.App.Desk;

/// <summary>La version en place, la suivante, et ce que Préau doit à d'autres.</summary>
internal sealed partial class VersionPage(IDesk desk) : DeskPage($"Préau {desk.Version}", "Un logiciel libre, sous licence GPL 3.")
{
    private static readonly TimeSpan DownloadTimeout = TimeSpan.FromMinutes(15);

    private UpdateStatus? _status;

    public override string Picture => "table-logiciels";

    [ObservableProperty]
    public partial IReadOnlyList<SheetRow> Rows { get; private set; } = [];

    [ObservableProperty]
    public partial string ActionLabel { get; private set; } = "";

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ActCommand))]
    public partial bool IsBusy { get; private set; }

    /// <summary>Pour l'accueil : un signe dans la marge et deux mots.</summary>
    public static (string? Sign, string Value) Summarize(UpdateStatus? status) => status switch
    {
        null => (null, "pas encore vérifié"),
        { Ready: { } version } => ("attention", $"version {version} prête"),
        { Problem: not null } => (null, "vérification impossible"),
        _ => ("coche", "à jour"),
    };

    public override async Task OpenAsync()
    {
        Show((await desk.SendAsync(new Request { Kind = RequestKind.Status })).Update);
        if (_status is null or { Problem: not null })
        {
            await ActAsync(); // La recherche automatique n'a pas eu lieu, ou pas abouti : inutile de laisser une erreur à l'écran.
        }
    }

    [RelayCommand(CanExecute = nameof(CanAct))]
    private async Task ActAsync()
    {
        if (_status?.Ready is not null)
        {
            desk.StartUpdate();
            return;
        }

        IsBusy = true;
        ActionLabel = "Recherche en cours";
        Reply reply = await desk.SendAsync(new Request { Kind = RequestKind.Update }, DownloadTimeout);
        IsBusy = false;
        Show(reply.Update);
    }

    private bool CanAct() => !IsBusy;

    private void Show(UpdateStatus? status)
    {
        _status = status;
        string version = status switch
        {
            null => "Recherche en cours",
            { Ready: { } ready } => $"La version {ready} est téléchargée et vérifiée",
            { Problem: { } problem } => problem,
            _ => "C'est la dernière version",
        };
        Rows =
        [
            new("Mise à jour", version, Summarize(status).Sign),
            new("Liste des logiciels", $"Numéro {desk.Software.Version}, elle suit les changements de Windows", "coche"),
            new("Polices", "Luciole, de Laurent Bourcellier et Jonathan Perez, CC BY 4.0. OpenDyslexic, licence OFL."),
            new("Fait avec", "Avalonia, .NET et LibreOffice"),
        ];
        ActionLabel = status?.Ready is null ? "Chercher une mise à jour" : "Installer maintenant";
    }
}
