using System.Globalization;
using Preau.App.Kit;
using Preau.App.Sheets;
using Preau.Core.Checks;
using Preau.Core.Link;
using Preau.Core.Updates;
using Preau.Windows.Accounts;
using Preau.Windows.Install;

namespace Preau.App.Setup;

/// <summary>
/// L'installation : des choix, un récapitulatif, puis un bouton « Installer ». Avant ce bouton, rien ne change sur le PC.
/// </summary>
internal sealed class SetupFlow(ISetupMachine machine, IKit kit) : SheetFlow
{
    private const long Gigabyte = 1L << 30;
    private const long NeededSpace = 2 * Gigabyte; // LibreOffice et ses extensions.

    private static readonly CultureInfo French = CultureInfo.GetCultureInfo("fr-FR");
    private static readonly TimeSpan AccountTimeout = TimeSpan.FromMinutes(2);
    private static readonly TimeSpan CheckTimeout = TimeSpan.FromMinutes(10);

    private readonly SheetRow _version = new($"Préau {machine.Version}", "Recherche d'une version plus récente", "points");
    private readonly SheetRow _password = new("Mot de passe", "Facultatif. Sans lui, l'élève ouvre le compte en un clic.") { Password = "" };
    private readonly List<KitChoice> _choices = [];
    private bool _hasAccount;
    private SheetRow? _studentRow;
    private WindowsAccount? _studentAccount;

    /// <summary>Ce que l'administrateur veut faire d'une chose de la trousse.</summary>
    private sealed class KitChoice(KitEntry entry, SheetRow row)
    {
        public KitEntry Entry { get; } = entry;

        public SheetRow Row { get; } = row;

        /// <summary>Le fichier donné par l'administrateur, pour une extension qui ne se télécharge pas.</summary>
        public string? File { get; set; }

        public bool IsWanted => !Entry.IsReady && (Row.IsChecked == true || File is not null);
    }

    private sealed record Job(SheetRow Row, Func<SheetRow, Task> Run, bool IsRequired);

    public override IReadOnlyList<SheetStep> Steps { get; } =
        [new(1, "Ce PC"), new(2, "Compte Examen"), new(3, "Trousse"), new(4, "Installation")];

    public override string TablePicture => "installation";

    public async Task StartAsync()
    {
        ShowWaiting("Un instant", "Préau regarde ce PC. Rien n'est installé pour l'instant.");
        Task searching = FindVersionAsync();
        IReadOnlyList<KitEntry> entries = await kit.ListAsync();
        _choices.AddRange(entries.Select(CreateChoice));
        ShowWindows();
        await searching;
    }

    private async Task FindVersionAsync()
    {
        Version? newer = await machine.FindNewerVersionAsync();
        _version.Text = newer is null ? "La version de ce fichier" : $"La version {newer} est sortie, mieux vaut installer celle-là";
        _version.Picture = newer is null ? "coche" : "attention";
        _version.Buttons = newer is null
            ? []
            : [new SheetButton("Télécharger", () => OpenAsync(Updater.LatestPage.AbsoluteUri), ButtonLook.Outlined) { Subject = $"Préau {newer}" }];
    }

    private void ShowWindows()
    {
        WindowsFacts facts = machine.ReadFacts();
        bool isNameTaken = facts.Account == ExamAccountState.NameTaken;
        _hasAccount = facts.Account == ExamAccountState.Ready;
        List<SheetRow> rows =
        [
            _version,
            new($"Windows 11 {facts.Edition}", $"Version {facts.Version}", facts.IsSupported ? "coche" : "croix"),
            new("Place libre", $"{(facts.FreeSpace / Gigabyte).ToString(French)} Go, les copies en demandent très peu", facts.FreeSpace > NeededSpace ? "coche" : "attention"),
        ];
        if (isNameTaken)
        {
            rows.Add(new SheetRow("Un compte « Examen » existe déjà", "Préau ne prend jamais le compte de quelqu'un. Le supprimer ou le renommer.", "croix")
            {
                Buttons = [new SheetButton("Ouvrir", () => OpenAsync("ms-settings:otherusers"), ButtonLook.Outlined) { Subject = "comptes de Windows" }],
            });
        }

        if (facts.SmartAppControl != SmartAppControl.Off)
        {
            rows.Add(new SheetRow("Contrôle intelligent des applications", "À désactiver : il bloquerait Préau un jour ou l'autre", "attention")
            {
                Buttons = [new SheetButton("Ouvrir", () => OpenAsync("windowsdefender://smartapp"), ButtonLook.Outlined)],
            });
        }

        SetStep(0);
        SheetButton cancel = new("Annuler", FinishAsync, ButtonLook.Soft);
        if (!facts.IsSupported)
        {
            Show(
                "Windows est trop ancien",
                "Préau a besoin de Windows 11, version 25H2 ou plus récente.",
                rows,
                cancel,
                new SheetButton("Ouvrir Windows Update", () => OpenAsync("ms-settings:windowsupdate")));
        }
        else if (isNameTaken)
        {
            Show("Ce PC convient, à un compte près", "Préau a regardé ce PC, sans rien changer.", rows, cancel, new SheetButton("Vérifier à nouveau", ShowWindowsAsync));
        }
        else
        {
            Show(
                facts.SmartAppControl == SmartAppControl.Off ? "Ce PC convient" : "Ce PC convient, à un réglage près",
                "Préau a regardé ce PC, sans rien changer. Trois questions, puis l'installation.",
                rows,
                cancel,
                new SheetButton("Continuer", _hasAccount ? ShowKitAsync : ShowAccountAsync));
        }
    }

    private Task ShowAccountAsync()
    {
        SetStep(1);
        Show(
            "Le compte Examen",
            "Un compte Windows à part, réservé aux contrôles. Il apparaîtra sur l'écran de connexion.",
            [
                new SheetRow("Rien de personnel dedans", "Il est remis à neuf avant chaque contrôle.", "coche"),
                _password,
                _studentRow ??= CreateStudentRow(),
            ],
            new SheetButton("Retour", ShowWindowsAsync, ButtonLook.Soft),
            new SheetButton("Continuer", ShowKitAsync));
        return Task.CompletedTask;
    }

    /// <summary>D'autres élèves pourront être ajoutés plus tard, dans Gestion.</summary>
    private SheetRow CreateStudentRow()
    {
        IReadOnlyList<WindowsAccount> accounts = machine.ListAccounts();
        SheetRow row = new("Compte habituel de l'élève", "Pour y retrouver ses copies et ses préférences.");
        WindowsAccount?[] choices = [.. accounts, null];
        row.Buttons = [.. choices.Select(a => new SheetButton(a?.Name ?? "Plus tard", () => ChooseAsync(a), ButtonLook.Choice) { Subject = row.Title })];
        ChooseAsync(WindowsAccounts.FindOnlyStudent(accounts));
        return row;

        Task ChooseAsync(WindowsAccount? account)
        {
            _studentAccount = account;
            foreach ((SheetButton button, WindowsAccount? choice) in row.Buttons.Zip(choices))
            {
                button.IsSelected = choice == account;
            }

            return Task.CompletedTask;
        }
    }

    private Task ShowKitAsync()
    {
        SetStep(2);
        Show(
            "Remplir la trousse",
            "Ce qui est coché sera téléchargé sur le site de chaque éditeur.",
            [.. _choices.Select(c => c.Row)],
            new SheetButton("Retour", _hasAccount ? ShowWindowsAsync : ShowAccountAsync, ButtonLook.Soft),
            new SheetButton("Continuer", ShowSummaryAsync));
        return Task.CompletedTask;
    }

    private KitChoice CreateChoice(KitEntry entry)
    {
        SheetRow row = new(entry.Name, entry.IsReady ? "Déjà sur ce PC" : entry.Description, entry.IsReady ? "coche" : null)
        {
            IsChecked = !entry.IsReady && entry.Action == KitAction.Install ? true : null,
        };
        KitChoice choice = new(entry, row);
        if (entry.Id == InstallState.Office && !entry.IsReady)
        {
            row.Text = "Indispensable pour écrire pendant un contrôle";
        }

        row.Buttons = entry.IsReady ? [] : entry.Action switch
        {
            KitAction.ChooseFile => [new SheetButton("Choisir le fichier", () => ChooseFileAsync(choice), ButtonLook.Outlined) { Subject = entry.Name }],
            KitAction.OpenSettings => [new SheetButton("Ouvrir Paramètres", OpenKitSettingsAsync, ButtonLook.Outlined) { Subject = entry.Name }],
            _ => [],
        };
        return choice;
    }

    private async Task ChooseFileAsync(KitChoice choice)
    {
        if (await kit.ChooseFileAsync() is { } file)
        {
            choice.File = file;
            choice.Row.Text = Path.GetFileName(file);
            choice.Row.Picture = "coche";
        }
    }

    /// <summary>Tout ce qui va changer sur le PC, avant de le faire.</summary>
    private Task ShowSummaryAsync()
    {
        SetStep(3);
        KitChoice[] wanted = [.. _choices.Where(c => c.IsWanted)];
        bool hasOffice = _choices.Any(c => c.Entry.Id == InstallState.Office && (c.Entry.IsReady || c.IsWanted));
        List<SheetRow> rows = [new($"Préau {machine.Version}", "Dans Program Files, avec un service, et un raccourci sur le Bureau")];
        if (!_hasAccount)
        {
            rows.Add(new SheetRow("Compte Examen", string.IsNullOrEmpty(_password.Password) ? "Un compte Windows standard, sans mot de passe" : "Un compte Windows standard, avec mot de passe"));
            rows.Add(new SheetRow("Espace de l'élève", _studentAccount is null ? "À relier plus tard à son compte, dans Gestion" : $"Dans le compte Windows « {_studentAccount.Name} »"));
        }

        if (wanted.Length > 0)
        {
            rows.Add(new SheetRow(wanted.Length == 1 ? "À ajouter dans la trousse" : $"{wanted.Length} choses dans la trousse", string.Join(", ", wanted.Select(c => c.Entry.Name))));
        }

        rows.Add(new SheetRow("Essai", "Chaque mode est essayé avec les droits du compte Examen"));
        Show(
            "Prêt à installer",
            "Rien n'a encore changé sur ce PC. Pendant l'installation, garder Internet allumé.",
            rows,
            new SheetButton("Annuler", FinishAsync, ButtonLook.Soft),
            new SheetButton("Retour", ShowKitAsync, ButtonLook.Soft),
            new SheetButton("Installer", InstallAsync));
        Note = hasOffice ? null : "Sans LibreOffice, aucune feuille ne s'ouvrira pendant un contrôle. Il pourra être ajouté plus tard, dans la trousse.";
        return Task.CompletedTask;
    }

    private Task InstallAsync()
    {
        List<Job> jobs = [new(new SheetRow($"Préau {machine.Version}", "Le programme et son service"), _ => machine.InstallProgramAsync(), IsRequired: true)];
        if (!_hasAccount)
        {
            jobs.Add(new Job(new SheetRow("Compte Examen", "Réservé aux contrôles"), _ => CreateAccountAsync(), IsRequired: true));
        }

        jobs.AddRange(_choices.Where(c => c.IsWanted).Select(c => new Job(new SheetRow(c.Entry.Name, c.Entry.Description), row => InstallAsync(c, row), IsRequired: false)));
        jobs.Add(new Job(new SheetRow("Essai de chaque mode", "Avec les droits du compte Examen"), CheckAsync, IsRequired: false));
        return RunAsync(jobs);
    }

    private async Task RunAsync(IReadOnlyList<Job> jobs)
    {
        SheetRow[] rows = [.. jobs.Select(j => j.Row)];
        Show("Installation en cours", "Quelques minutes. Ne pas éteindre le PC, et garder Internet allumé.", rows);
        CanLeave = false;
        foreach (Job job in jobs)
        {
            if (!await TryAsync(job) && job.IsRequired)
            {
                CanLeave = true;
                Show("L'installation s'est arrêtée", $"{job.Row.Title} : {job.Row.Text}", rows, new SheetButton("Fermer", FinishAsync, ButtonLook.Soft), new SheetButton("Réessayer", InstallAsync));
                return;
            }
        }

        CanLeave = true;
        ShowResult(jobs);
    }

    private void ShowResult(IReadOnlyList<Job> jobs)
    {
        Job[] failed = [.. jobs.Where(j => j.Row.Picture == "croix")];
        foreach (Job job in failed)
        {
            job.Row.Buttons = [new SheetButton("Réessayer", () => RetryAsync(jobs, job), ButtonLook.Outlined) { Subject = job.Row.Title }];
        }

        Show(
            failed.Length == 0 ? "Préau est installé" : "Préau est installé, il reste un point à régler",
            failed.Length == 0 ? "Tout marche. Le raccourci « Préau » est sur le Bureau." : "Le reste marche. Ce point peut aussi se régler plus tard, dans Gestion.",
            [.. jobs.Select(j => j.Row)],
            new SheetButton("Terminer", FinishAsync, ButtonLook.Outlined),
            new SheetButton("Ouvrir Gestion", OpenManagementAsync));
        Note = "Dernière étape à faire avec l'élève : ouvrir « Examen » et rendre une copie pour de vrai.";
    }

    private async Task RetryAsync(IReadOnlyList<Job> jobs, Job failed)
    {
        Buttons = [];
        CanLeave = false;
        await TryAsync(failed);
        if (failed != jobs[^1])
        {
            await TryAsync(jobs[^1]); // L'essai compte ce qui vient d'arriver.
        }

        CanLeave = true;
        ShowResult(jobs);
    }

    private static async Task<bool> TryAsync(Job job)
    {
        SheetRow row = job.Row;
        string text = row.Text;
        row.Buttons = [];
        row.Picture = "points";
        try
        {
            await job.Run(row);
            row.Picture = "coche";
            row.Text = row.Outcome ?? text;
            return true;
        }
        catch (Exception e) when (IsExpected(e))
        {
            row.Picture = "croix";
            row.Text = e.Message;
            return false;
        }
    }

    private async Task CreateAccountAsync()
    {
        Reply reply = await machine.SendAsync(
            new Request { Kind = RequestKind.CreateAccount, Password = _password.Password, StudentAccount = _studentAccount?.Sid ?? "" }, AccountTimeout);
        if (!reply.Ok)
        {
            throw new InvalidOperationException(reply.Message ?? "Le compte n'a pas pu être créé.");
        }

        _hasAccount = true;
        _password.Password = "";
    }

    private Task InstallAsync(KitChoice choice, SheetRow row) => choice.File is { } file
        ? kit.ImportAsync(choice.Entry.Id, file)
        : kit.InstallAsync(choice.Entry.Id, new Progress<string>(text => row.Text = text));

    private async Task CheckAsync(SheetRow row)
    {
        row.Text = "Une minute ou deux";
        Reply reply = await machine.SendAsync(new Request { Kind = RequestKind.Check }, CheckTimeout);
        if (reply.Report is not { } report)
        {
            throw new InvalidOperationException(reply.Message ?? "Préau n'a pas pu tout vérifier.");
        }

        CheckItem[] wrong = [.. report.Items.Where(i => i.State is CheckState.Blocked or CheckState.Open or CheckState.Failed)];
        if (wrong.Length > 0)
        {
            throw new InvalidOperationException($"À revoir : {string.Join(", ", wrong.Select(i => i.Name))}");
        }

        CheckItem[] missing = [.. report.Items.Where(i => i.State == CheckState.Missing)];
        row.Outcome = missing.Length == 0
            ? "Internet se coupe, seuls les bons logiciels s'ouvrent, les copies sont gardées"
            : $"Réussi. Pas encore installé : {string.Join(", ", missing.Select(i => i.Name))}";
    }

    private Task ShowWindowsAsync()
    {
        ShowWindows();
        return Task.CompletedTask;
    }

    private Task OpenKitSettingsAsync()
    {
        kit.OpenSettings();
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

    private static bool IsExpected(Exception e) =>
        e is IOException or InvalidOperationException or UnauthorizedAccessException or TimeoutException or InvalidDataException
            or System.ComponentModel.Win32Exception;
}
