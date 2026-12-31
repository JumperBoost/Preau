using System.Globalization;
using Avalonia.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Preau.App.Kit;
using Preau.App.Sheets;
using Preau.Core.Aids;
using Preau.Core.Checks;
using Preau.Core.Copies;
using Preau.Core.Link;
using Preau.Core.Sessions;
using Preau.Core.Settings;
using Preau.Core.Updates;

namespace Preau.App.Desk;

/// <summary>Un mode sur l'accueil.</summary>
/// <param name="Size">Hauteur de la tuile.</param>
/// <param name="Problem">Ce qui manque à ce mode, ou null.</param>
internal sealed record ModeTile(string Name, string Aids, IBrush Color, string Picture, string? Problem, double Size)
{
    private const double Tall = 110;
    private const double Short = 80;

    /// <summary>Le dessin et le signe au-dessus du nom, ou seulement le signe à droite.</summary>
    public bool IsTall => Size > Tall;

    public bool HasAids => Size > Short;

    public bool IsReady => Problem is null;
}

/// <summary>Une ligne de l'accueil, qui ouvre une page.</summary>
internal sealed record HomeLine(string? Number, string? Sign, string Name, string Value, IRelayCommand Command);

/// <summary>La page de Gestion qui règle un problème.</summary>
internal enum Remedy
{
    None,
    Kit,
    Software,
}

/// <summary>Ce qu'il faut savoir avant le prochain contrôle, en une phrase.</summary>
internal sealed record Readiness(bool IsReady, string Title, string? Detail, Remedy Remedy = Remedy.None)
{
    /// <summary>Ce qui s'affiche avant la première réponse du service.</summary>
    public static Readiness Loading { get; } = new(true, "Un instant", "Préau regarde si tout est prêt.");

    public static Readiness Ready { get; } = new(true, "Prêt pour le prochain contrôle", null);

    public string? RemedyLabel => Remedy switch
    {
        Remedy.Kit => "Installer",
        Remedy.Software => "Voir le détail",
        _ => null,
    };

    public static Readiness From(Reply status, HealthReport? report, PreauSettings settings)
    {
        if (!status.Ok)
        {
            return new(false, "Préau ne répond pas", "Redémarrer le PC. Si cela continue, réinstaller Préau.");
        }

        if (status is { Installed: true, Exam: null })
        {
            return new(false, "Le compte Examen n'est pas surveillé", "Préau réessaie toutes les minutes. Si cela continue, redémarrer le PC.");
        }

        if (status.Exam is { Phase: not ExamPhase.Idle })
        {
            return new(true, "Un contrôle est en cours", null);
        }

        if (report is null)
        {
            return new(true, "Première vérification en cours", null);
        }

        CheckItem[] broken = [.. report.Items.Where(i => i.State is CheckState.Blocked or CheckState.Open or CheckState.Failed)];
        CheckItem[] missing = [.. report.Items.Where(i => i.State == CheckState.Missing)];
        if (missing.FirstOrDefault(AidProblem.IsLibreOffice) is { } required)
        {
            return new(false, $"{required.Name} n'est pas installé", "Sans lui, aucune feuille ne s'ouvre.", Remedy.Kit);
        }

        if (broken.Length > 0)
        {
            return new(false, "À vérifier avant le prochain contrôle", string.Join(", ", broken.Select(i => i.Name)), Remedy.Software);
        }

        return missing.Length switch
        {
            0 => Ready,
            1 => new(true, "Prêt, mais il manque une aide", missing[0].Name, Remedy.Kit),
            _ => new(true, $"Prêt, mais il manque {missing.Length} aides", string.Join(", ", missing.Select(i => i.Name)), Remedy.Kit),
        };
    }

    public static string DescribeTime(DateTimeOffset time, DateTimeOffset now)
    {
        CultureInfo french = CultureInfo.GetCultureInfo("fr-FR");
        DateTime local = time.LocalDateTime;
        int days = (now.LocalDateTime.Date - local.Date).Days;
        string day = days switch { 0 => "aujourd'hui", 1 => "hier", _ => "le " + local.ToString(local.Day == 1 ? "'1er' MMMM" : "d MMMM", french) };
        return $"Vérifié {day} à {local.ToString("H' h 'mm", french)}.";
    }
}

/// <summary>Gestion : l'accueil et ses pages.</summary>
internal sealed partial class DeskFlow : ObservableObject
{
    private const int RecentCopies = 3;
    private const int ModePictures = 3;
    private const int MostInOneRow = 3;
    private const double ModesHeight = 190;
    private const double ModesSpacing = 12;

    private static readonly TimeSpan Patience = TimeSpan.FromMilliseconds(150);
    private static readonly TimeSpan CheckTimeout = TimeSpan.FromMinutes(10);

    private readonly IDesk _desk;
    private readonly TimeProvider _clock;
    private readonly Action<Appearance> _applyAppearance;
    private readonly CopiesPage _copies;
    private readonly KitPage _kit;
    private readonly ModesPage _modes;
    private readonly SoftwarePage _software;
    private readonly SettingsPage _settingsPage;
    private readonly VersionPage _version;
    private readonly InternetPage _internet = new();
    private readonly DeparturePage _departure;
    private PreauSettings _settings;
    private HealthReport? _report;
    private UpdateStatus? _update;
    private bool _isRefreshing;

    public DeskFlow(IDesk desk, IKit kit, PreauSettings settings, TimeProvider clock, Action<Appearance> applyAppearance)
    {
        _desk = desk;
        _settings = settings;
        _clock = clock;
        _applyAppearance = applyAppearance;
        _copies = new CopiesPage(desk, () => _settings);
        _kit = new KitPage(desk, kit, () => _settings, Save, () => Catalog);
        _modes = new ModesPage(() => _settings, Save, () => Catalog, () => _report);
        _software = new SoftwarePage(desk, () => _settings, () => Catalog, () => _report);
        _version = new VersionPage(desk, () => _settings);
        _settingsPage = new SettingsPage(desk, () => _settings, Save);
        Departure departure = new(desk, settings.AccountName);
        departure.Left += (_, _) => Page = null;
        _departure = new DeparturePage(departure);
    }

    /// <summary>Null : l'accueil.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsHome))]
    public partial DeskPage? Page { get; private set; }

    public bool IsHome => Page is null;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsLoading))]
    public partial Readiness Status { get; private set; } = Readiness.Loading;

    public bool IsLoading => ReferenceEquals(Status, Readiness.Loading);

    [ObservableProperty]
    public partial string CheckedText { get; private set; } = "";

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(CheckCommand))]
    public partial bool IsChecking { get; private set; }

    [ObservableProperty]
    public partial IReadOnlyList<ModeTile> Modes { get; private set; } = [];

    /// <summary>Au-delà de trois, les modes passent sur plusieurs lignes : leur nom reste entier.</summary>
    [ObservableProperty]
    public partial int ModeColumns { get; private set; } = 3;

    [ObservableProperty]
    public partial IReadOnlyList<HomeLine> Lines { get; private set; } = [];

    [ObservableProperty]
    public partial IReadOnlyList<CopyCard> Copies { get; private set; } = [];

    /// <summary>Faux : la table montre où elles arriveront.</summary>
    [ObservableProperty]
    public partial bool HasNoCopies { get; private set; }

    [ObservableProperty]
    public partial string CopiesTitle { get; private set; } = "Copies";

    [ObservableProperty]
    public partial bool HasMoreCopies { get; private set; }

    [ObservableProperty]
    public partial string KitTitle { get; private set; } = "";

    [ObservableProperty]
    public partial string KitText { get; private set; } = "";

    private AidCatalog Catalog => AidCatalog.LoadBuiltin().With(_settings.CustomAids);

    /// <summary>À l'ouverture, puis toutes les quelques secondes : une vérification ou un contrôle a pu passer.</summary>
    public async Task RefreshAsync()
    {
        if (!IsHome || IsChecking || _isRefreshing)
        {
            return;
        }

        _isRefreshing = true;
        Task<IReadOnlyList<StoredCopy>> copies = Task.Run(_desk.ListCopies);
        Reply status = await _desk.SendAsync(new Request { Kind = RequestKind.Status });
        _report = status.Report ?? _report;
        _update = status.Update ?? _update;
        LoadHome(await copies);
        CheckedText = _report is { } report ? Readiness.DescribeTime(report.Time, _clock.GetLocalNow()) : "";
        Status = Readiness.From(status, _report, _settings);
        _isRefreshing = false;
    }

    [RelayCommand(CanExecute = nameof(CanCheck))]
    private async Task CheckAsync()
    {
        IsChecking = true;
        CheckedText = "Vérification en cours, une minute ou deux.";
        Reply reply = await _desk.SendAsync(new Request { Kind = RequestKind.Check }, CheckTimeout);
        _report = reply.Report ?? _report;
        IsChecking = false;
        await RefreshAsync();
    }

    private bool CanCheck() => !IsChecking;

    [RelayCommand]
    private Task OpenCopiesAsync() => OpenAsync(_copies);

    [RelayCommand]
    private async Task OpenCopyAsync(CopyCard card)
    {
        Page = _copies;
        await _copies.SelectAsync(card.Copy.Folder);
    }

    [RelayCommand]
    private Task OpenKitAsync() => OpenAsync(_kit);

    [RelayCommand]
    private async Task AddAidAsync()
    {
        await OpenAsync(_kit);
        await _kit.AddCommand.ExecuteAsync(null);
    }

    [RelayCommand]
    private Task OpenModesAsync() => OpenAsync(_modes);

    [RelayCommand]
    private Task OpenSoftwareAsync() => OpenAsync(_software);

    [RelayCommand]
    private Task OpenInternetAsync() => OpenAsync(_internet);

    [RelayCommand]
    private Task OpenVersionAsync() => OpenAsync(_version);

    [RelayCommand]
    private Task OpenSettingsAsync() => OpenAsync(_settingsPage);

    [RelayCommand]
    private Task OpenDepartureAsync() => OpenAsync(_departure);

    /// <summary>Le bouton à côté du problème annoncé sur l'accueil.</summary>
    [RelayCommand]
    private Task FixAsync() => OpenAsync(Status.Remedy == Remedy.Kit ? _kit : _software);

    [RelayCommand]
    private async Task GoHomeAsync()
    {
        Page = null;
        await RefreshAsync();
    }

    /// <summary>La page s'ouvre tout de suite. Si son contenu tarde, elle le dit.</summary>
    private async Task OpenAsync(DeskPage page)
    {
        Task opening = page.OpenAsync();
        await opening.WaitAsync(Patience).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing | ConfigureAwaitOptions.ContinueOnCapturedContext);
        if (!opening.IsCompleted)
        {
            page.IsLoading = true;
            Page = page;
        }

        await opening;
        page.IsLoading = false;
        Page = page;
    }

    private void LoadHome(IReadOnlyList<StoredCopy> stored)
    {
        HashSet<string> missing = [.. (_report?.Items ?? []).Where(i => i.State != CheckState.Ok && i.AidId is not null).Select(i => i.AidId!)];
        int count = _settings.Modes.Count;
        ModeColumns = count > MostInOneRow ? 2 : count;
        int rows = (count + ModeColumns - 1) / ModeColumns;
        double size = (ModesHeight - (ModesSpacing * (rows - 1))) / rows;
        Modes =
        [
            .. _settings.Modes.Select((m, i) => new ModeTile(
                m.Name,
                m.Aids.Count switch { 0 => "aucune aide", 1 => "1 aide", int n => $"{n} aides" },
                Colors.Of(m.Color),
                $"mode-{(i % ModePictures) + 1}",
                DescribeProblem(m, missing),
                size)),
        ];
        _software.Load();
        bool isSoftwareFine = _software.Problems.Count == 0;
        (string? Sign, string Value) version = VersionPage.Summarize(_update);
        Lines =
        [
            new(isSoftwareFine ? _software.Allowed.Count.ToString(CultureInfo.InvariantCulture) : null, isSoftwareFine ? null : "attention", "Logiciels", isSoftwareFine ? "autorisés" : "à vérifier", OpenSoftwareCommand),
            new(null, "coche", "Internet", "coupé pendant le contrôle", OpenInternetCommand),
            new(null, version.Sign, $"Préau {_desk.Version}", version.Value, OpenVersionCommand),
            new(null, null, "Réglages", "police, thème, compte", OpenSettingsCommand),
        ];
        CopyCard[] copies = [.. stored.Select((c, i) => new CopyCard(c, _settings, i))];
        Copies = [.. copies.Take(RecentCopies)];
        HasMoreCopies = copies.Length > RecentCopies;
        HasNoCopies = copies.Length == 0;
        CopiesTitle = copies.Length switch { 0 => "Copies", 1 => "1 copie", int n => $"{n} copies" };
        Aid[] ready = [.. Catalog.All.Where(a => _settings.Modes.Any(m => m.Allows(a.Id)) && !missing.Contains(a.Id))];
        KitTitle = ready.Length switch { 0 => "La trousse est vide", 1 => "1 aide dans la trousse", int n => $"{n} aides dans la trousse" };
        KitText = string.Join(", ", ready.Select(a => a.Name));
    }

    private string? DescribeProblem(ExamMode mode, HashSet<string> missing)
    {
        string[] names = [.. mode.Aids.Where(missing.Contains).Select(id => Catalog.Find(id)?.Name).OfType<string>()];
        return names.Length == 0 ? null : $"Il manque : {string.Join(", ", names)}";
    }

    private void Save(PreauSettings settings)
    {
        _settings = settings;
        _applyAppearance(settings.Appearance);
        _desk.SaveSettings(settings);
    }
}

/// <summary>Ce que Préau fait d'Internet. Rien à régler : c'est la même chose dans tous les modes.</summary>
internal sealed class InternetPage() : DeskPage("Internet", "Coupé à l'ouverture du contrôle, rétabli à la fermeture.")
{
    public override object? Side { get; } = new TablePicture("table-internet");

    public IReadOnlyList<SheetRow> Rows { get; } =
    [
        new("Wi-Fi et câble", "Éteints pour tout le PC, le temps du contrôle.", "coche"),
        new("Compte Examen", "Aucun logiciel de ce compte ne peut sortir sur Internet.", "coche"),
        new("Téléphone branché", "L'étiquette devient jaune et demande de le débrancher.", "coche"),
        new("Retour automatique", "Même si le PC s'éteint, Internet revient dans la session habituelle.", "coche"),
    ];
}
