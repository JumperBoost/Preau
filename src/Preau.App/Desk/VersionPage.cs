using CommunityToolkit.Mvvm.ComponentModel;
using Preau.App.Sheets;
using Preau.Core.Link;
using Preau.Core.Settings;
using Preau.Core.Updates;

namespace Preau.App.Desk;

/// <summary>La version en place, la suivante, le rapport de panne, et ce que Préau doit à d'autres.</summary>
internal sealed partial class VersionPage : DeskPage
{
    private static readonly TimeSpan DownloadTimeout = TimeSpan.FromMinutes(15);
    private static readonly Uri Source = new("https://github.com/JumperBoost/Preau");

    private readonly IDesk _desk;
    private readonly Func<PreauSettings> _settings;
    private readonly SheetRow _update = new("Mise à jour", "");
    private readonly SheetRow _report = new("Rapport de panne", "Tout ce qu'il faut pour chercher une panne, sans aucun nom de personne");
    private UpdateStatus? _status;
    private bool _isSearching;

    public VersionPage(IDesk desk, Func<PreauSettings> settings)
        : base($"Préau {desk.Version}", "Place aux idées.")
    {
        _desk = desk;
        _settings = settings;
        _report.Buttons = [new SheetButton("Enregistrer", SaveReportAsync, ButtonLook.Outlined) { Subject = _report.Title }];
        Rows =
        [
            _update,
            new("Liste des logiciels", $"Numéro {desk.Software.Version}, elle suit les changements de Windows", "coche"),
            _report,
            new("Un logiciel libre", "Son code est ouvert à tous, sous licence GPL 3")
            {
                Buttons = [new SheetButton("Voir sur GitHub", OpenSource, ButtonLook.Outlined) { Subject = "code de Préau" }],
            },
            new("Fait avec", "Avalonia, .NET et LibreOffice. Polices Luciole, de Laurent Bourcellier et Jonathan Perez, CC BY 4.0, et OpenDyslexic, OFL."),
        ];
    }

    public override string? Help => "pannes";

    public override object? Side { get; } = new TablePicture("table-logiciels");

    public IReadOnlyList<SheetRow> Rows { get; }

    /// <summary>Pour l'accueil : un signe dans la marge et deux mots.</summary>
    public static (string? Sign, string Value) Summarize(UpdateStatus? status) => status switch
    {
        null => (null, "recherche en cours"),
        { Ready: { } version } => ("attention", $"version {version} prête"),
        { Problem: not null } => (null, "recherche à refaire"),
        _ => ("coche", "à jour"),
    };

    public override async Task OpenAsync()
    {
        Show((await _desk.SendAsync(new Request { Kind = RequestKind.Status })).Update);
        if (_status is null or { Problem: not null })
        {
            _ = SearchAsync(); // Inutile de laisser une erreur d'hier à l'écran.
        }
    }

    private async Task SearchAsync()
    {
        if (_isSearching)
        {
            return;
        }

        _isSearching = true;
        _update.Buttons = [];
        _update.Picture = "points";
        _update.Text = "Recherche en cours";
        Reply reply = await _desk.SendAsync(new Request { Kind = RequestKind.Update }, DownloadTimeout);
        _isSearching = false;
        Show(reply.Update ?? _status);
    }

    private void Show(UpdateStatus? status)
    {
        if (_isSearching)
        {
            return;
        }

        _status = status;
        _update.Picture = Summarize(status).Sign;
        _update.Text = status switch
        {
            null => "Pas encore cherchée",
            { Ready: { } ready } => $"La version {ready} est téléchargée et vérifiée",
            { Problem: { } problem } => problem,
            _ => "C'est la dernière version",
        };
        _update.Buttons =
        [
            status?.Ready is null
                ? new SheetButton("Chercher", SearchAsync, ButtonLook.Outlined) { Subject = _update.Title }
                : new SheetButton("Installer maintenant", InstallAsync) { Subject = _update.Title },
        ];
    }

    private Task InstallAsync()
    {
        _desk.StartUpdate();
        return Task.CompletedTask;
    }

    private async Task SaveReportAsync()
    {
        try
        {
            if (await _desk.SaveReportAsync(_settings()))
            {
                (_report.Picture, _report.Text) = ("coche", "Enregistré. Il peut être envoyé à la personne qui aide.");
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            (_report.Picture, _report.Text) = ("croix", e.Message);
        }
    }

    private Task OpenSource()
    {
        _desk.OpenPage(Source);
        return Task.CompletedTask;
    }
}
