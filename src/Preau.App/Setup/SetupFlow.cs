using System.Globalization;
using Preau.App.Kit;
using Preau.App.Sheets;
using Preau.Core.Checks;
using Preau.Core.Link;
using Preau.Windows.Install;

namespace Preau.App.Setup;

/// <summary>L'installation, en quatre étapes. Reprend où elle en était si elle a été interrompue.</summary>
internal sealed class SetupFlow(ISetupMachine machine, IKit kit) : SheetFlow
{
    private const long Gigabyte = 1L << 30;
    private const long NeededSpace = 2 * Gigabyte; // LibreOffice et ses extensions.

    private static readonly CultureInfo French = CultureInfo.GetCultureInfo("fr-FR");
    private static readonly TimeSpan Short = TimeSpan.FromSeconds(20);
    private static readonly TimeSpan Long = TimeSpan.FromMinutes(10);

    private bool _installed;

    public override IReadOnlyList<SheetStep> Steps { get; } =
        [new(1, "Windows"), new(2, "Compte Examen"), new(3, "Aides"), new(4, "Essai")];

    public override string TablePicture => "installation";

    public async Task StartAsync()
    {
        Reply status = await machine.SendAsync(new Request { Kind = RequestKind.Status }, Short);
        _installed = status is { Ok: true, Installed: true };
        ShowWindows();
    }

    private void ShowWindows()
    {
        WindowsFacts facts = machine.ReadFacts();
        List<SheetRow> rows =
        [
            new($"Windows 11 {facts.Edition}", $"Version {facts.Version}", facts.IsSupported ? "coche" : "croix"),
            new("Place libre", $"{(facts.FreeSpace / Gigabyte).ToString(French)} Go, les copies en demandent très peu", facts.FreeSpace > NeededSpace ? "coche" : "attention"),
            new("Compte administrateur", "Il servira à ouvrir Gestion", "coche"),
        ];
        if (facts.SmartAppControl != SmartAppControl.Off)
        {
            rows.Add(new SheetRow("Contrôle intelligent des applications", "À désactiver : il bloquerait Préau un jour ou l'autre", "attention")
            {
                Buttons = [new SheetButton("Ouvrir", () => OpenAsync("windowsdefender://smartapp"), ButtonLook.Outlined)],
            });
        }

        SetStep(0);
        SheetButton cancel = new("Annuler", CancelAsync, ButtonLook.Soft);
        if (!facts.IsSupported)
        {
            Show(
                "Windows est trop ancien",
                "Préau a besoin de Windows 11, version 25H2 ou plus récente.",
                rows,
                cancel,
                new SheetButton("Ouvrir Windows Update", () => OpenAsync("ms-settings:windowsupdate")));
            return;
        }

        Show(
            facts.SmartAppControl == SmartAppControl.Off ? "Ce PC convient" : "Ce PC convient, à un réglage près",
            facts.SmartAppControl == SmartAppControl.Off ? "Préau a vérifié Windows. Rien à régler." : "Préau a vérifié Windows.",
            rows,
            cancel,
            new SheetButton("Continuer", _installed ? ShowKitAsync : ShowAccountAsync));
    }

    private Task ShowAccountAsync()
    {
        SetStep(1);
        Show(
            "Le compte Examen",
            "Un compte Windows à part, réservé aux contrôles. Il apparaîtra sur l'écran de connexion.",
            [
                new SheetRow("Rien de personnel dedans", "Il est remis à neuf avant chaque contrôle.", "coche"),
                new SheetRow("Mot de passe", "Facultatif. Sans lui, l'élève ouvre le compte en un clic.") { HasPassword = true },
            ],
            new SheetButton("Retour", ShowWindowsAsync, ButtonLook.Soft),
            new SheetButton("Créer le compte", CreateAccountAsync));
        return Task.CompletedTask;
    }

    private async Task CreateAccountAsync()
    {
        CanLeave = false;
        Text = "Création du compte, quelques secondes.";
        Note = null;
        Buttons = [];
        string? failure = null;
        try
        {
            await machine.InstallServiceAsync();
            Reply reply = await machine.SendAsync(
                new Request { Kind = RequestKind.CreateAccount, Password = Password.Length == 0 ? null : Password }, TimeSpan.FromMinutes(2));
            failure = reply.Ok ? null : reply.Message;
            _installed = reply.Ok;
        }
        catch (Exception e) when (IsExpected(e))
        {
            failure = e.Message;
        }

        CanLeave = true;
        if (_installed)
        {
            Password = "";
            await ShowKitAsync();
            return;
        }

        await ShowAccountAsync();
        Note = failure ?? "Le compte n'a pas pu être créé.";
    }

    private async Task ShowKitAsync()
    {
        SetStep(2);
        IReadOnlyList<KitEntry> entries = await kit.ListAsync();
        Show(
            "Remplir la trousse",
            "LibreOffice suffit pour commencer. Le reste peut attendre.",
            [.. entries.Select(CreateRow)],
            new SheetButton("Continuer", RunTrialAsync));
    }

    private SheetRow CreateRow(KitEntry entry)
    {
        SheetRow row = new(entry.Name, entry.Description, entry.IsReady ? "coche" : null);
        row.Buttons = entry.IsReady ? [] : entry.Action switch
        {
            KitAction.Install => [new SheetButton("Installer", () => InstallAsync(entry, row)) { Subject = entry.Name }],
            KitAction.ChooseFile => [new SheetButton("Choisir le fichier", () => ImportAsync(entry, row), ButtonLook.Outlined) { Subject = entry.Name }],
            KitAction.OpenSettings => [new SheetButton("Ouvrir Paramètres", OpenKitSettingsAsync, ButtonLook.Outlined) { Subject = entry.Name }],
            _ => [],
        };
        return row;
    }

    private Task InstallAsync(KitEntry entry, SheetRow row) => ChangeKitAsync(row, () =>
    {
        row.Text = "Téléchargement";
        Progress<double> progress = new(part => row.Text = part < 1 ? $"Téléchargement, {(int)(part * 100)} %" : "Installation");
        return kit.InstallAsync(entry.Id, progress);
    });

    private async Task ImportAsync(KitEntry entry, SheetRow row)
    {
        if (await kit.ChooseFileAsync() is { } file)
        {
            await ChangeKitAsync(row, () => kit.ImportAsync(entry.Id, file));
        }
    }

    /// <summary>« Continuer » attend que rien ne soit à moitié installé.</summary>
    private async Task ChangeKitAsync(SheetRow row, Func<Task> change)
    {
        string text = row.Text;
        IReadOnlyList<SheetButton> actions = row.Buttons;
        IReadOnlyList<SheetButton> buttons = Buttons;
        row.Buttons = [];
        row.Picture = "points";
        Buttons = [];
        Note = null;
        CanLeave = false;
        try
        {
            await change();
            row.Text = text;
            row.Picture = "coche";
        }
        catch (Exception e) when (IsExpected(e))
        {
            row.Text = text;
            row.Picture = "croix";
            row.Buttons = actions;
            Note = e is HttpRequestException ? $"{row.Title} n'a pas pu être téléchargé. Vérifier Internet, puis recommencer." : e.Message;
        }

        CanLeave = true;
        Buttons = buttons;
    }

    private Task OpenKitSettingsAsync()
    {
        kit.OpenSettings();
        return Task.CompletedTask;
    }

    private async Task RunTrialAsync()
    {
        SetStep(3);
        Show("Essai en cours", "Préau essaie chaque mode avec les droits du compte Examen. Une minute ou deux.", [new SheetRow("Internet, logiciels et copies", "", "points")]);
        CanLeave = false;
        Reply reply = await machine.SendAsync(new Request { Kind = RequestKind.Check }, Long);
        CanLeave = true;
        SheetButton back = new("Retour", ShowKitAsync, ButtonLook.Soft);
        if (reply.Report is not { } report)
        {
            Show("L'essai n'a pas abouti", reply.Message ?? "Préau n'a pas pu tout vérifier.", [], back, new SheetButton("Réessayer", RunTrialAsync));
            return;
        }

        CheckItem[] missing = [.. report.Items.Where(i => i.State == CheckState.Missing)];
        CheckItem[] wrong = [.. report.Items.Where(i => i.State is CheckState.Blocked or CheckState.Open or CheckState.Failed)];
        List<SheetRow> rows =
        [
            Describe(report, CheckIds.Internet, "Internet", "Coupé dans le compte Examen, ouvert dans les autres"),
            wrong.Any(i => !IsSystem(i))
                ? new SheetRow("Logiciels", "À revoir : " + Names(wrong.Where(i => !IsSystem(i))), "croix")
                : new SheetRow("Logiciels", "Seuls ceux du contrôle s'ouvrent", "coche"),
            Describe(report, CheckIds.Copies, "Copies", "Enregistrées et relues"),
        ];
        if (missing.Length > 0)
        {
            rows.Add(new SheetRow("Pas encore installé", Names(missing), "attention"));
        }

        Show(
            wrong.Length == 0 ? "Tout marche" : "Il reste quelque chose à régler",
            "Préau a essayé chaque mode avec les droits du compte Examen.",
            rows,
            wrong.Length == 0
                ? [back, new SheetButton("Terminer", FinishAsync, ButtonLook.Outlined), new SheetButton("Ouvrir Gestion", OpenManagementAsync)]
                : [back, new SheetButton("Réessayer", RunTrialAsync)]);
        Note = "Dernière étape à faire avec l'élève : ouvrir « Examen » et rendre une copie pour de vrai.";
    }

    private static SheetRow Describe(HealthReport report, string id, string name, string text)
    {
        CheckItem? item = report.Items.FirstOrDefault(i => i.Id == id);
        return item?.State == CheckState.Ok ? new SheetRow(name, text, "coche") : new SheetRow(name, item?.Detail ?? "Pas vérifié", "croix");
    }

    private static bool IsSystem(CheckItem item) => item.Id is CheckIds.Internet or CheckIds.Copies;

    private static string Names(IEnumerable<CheckItem> items) => string.Join(", ", items.Select(i => i.Name));

    private Task ShowWindowsAsync()
    {
        ShowWindows();
        return Task.CompletedTask;
    }

    private Task OpenManagementAsync()
    {
        machine.OpenManagement();
        return FinishAsync();
    }

    private Task OpenAsync(string address)
    {
        machine.Open(address);
        return Task.CompletedTask;
    }

    private async Task CancelAsync()
    {
        if (!_installed)
        {
            await Task.Run(machine.Abandon);
        }

        await FinishAsync();
    }

    private static bool IsExpected(Exception e) =>
        e is IOException or InvalidOperationException or UnauthorizedAccessException or HttpRequestException or TimeoutException
            or OperationCanceledException or InvalidDataException or System.ComponentModel.Win32Exception;
}
