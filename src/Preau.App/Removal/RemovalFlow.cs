using System.Globalization;
using System.Text;
using Preau.App.Sheets;
using Preau.Core.Link;

namespace Preau.App.Removal;

/// <summary>Le retrait. Si une étape échoue, Préau reste en place pour pouvoir recommencer.</summary>
internal sealed class RemovalFlow(IRemovalMachine machine) : SheetFlow
{
    private readonly int _copies = machine.CountCopies();
    private readonly int _deleted = machine.CountDeletedCopies();
    private bool _keepCopies = true;
    private string? _folder;
    private bool _isUndone;

    public override string TablePicture => "gomme-table";

    private bool HasCopies => Total > 0;

    private int Total => _copies + _deleted;

    private string CopiesName => _copies == 0 ? "La corbeille" : Total == 1 ? "La copie" : $"Les {Total} copies";

    private bool IsPlural => _copies > 0 && Total > 1;

    private string TrashText => _deleted == 0 || _copies == 0 ? "" : ", corbeille comprise";

    public void Start()
    {
        List<SheetRow> rows =
        [
            new("Le compte Examen", "Supprimé, avec ses fichiers", "gomme"),
            new("Les blocages", "Logiciels et Internet, tout est rétabli", "gomme"),
            new("Le programme", "Ses réglages, ses raccourcis et ses vérifications", "gomme"),
            new("Les autres logiciels", "LibreOffice reste installé", "coche"),
        ];
        if (HasCopies)
        {
            rows.Add(CreateCopiesRow());
        }

        Show(
            "Retirer Préau de ce PC ?",
            "Windows redeviendra comme avant l'installation.",
            rows,
            new SheetButton("Annuler", FinishAsync, ButtonLook.Soft),
            new SheetButton("Retirer Préau", RunAsync));
    }

    private SheetRow CreateCopiesRow()
    {
        SheetRow row = new(CopiesName, "");
        row.Buttons =
        [
            new SheetButton("Garder", () => ChooseAsync(true), ButtonLook.Choice) { Subject = "copies" },
            new SheetButton("Supprimer", () => ChooseAsync(false), ButtonLook.Choice) { Subject = "copies" },
        ];
        ChooseAsync(true);
        return row;

        Task ChooseAsync(bool isKept)
        {
            _keepCopies = isKept;
            row.Buttons[0].IsSelected = isKept;
            row.Buttons[1].IsSelected = !isKept;
            row.Picture = isKept ? "coche" : "gomme";
            row.Text = (isKept ? "Dans Documents, dossier « Copies Préau »" : IsPlural ? "Effacées pour de bon" : "Effacée pour de bon") + TrashText;
            return Task.CompletedTask;
        }
    }

    private async Task RunAsync()
    {
        bool isKeeping = HasCopies && _keepCopies;
        List<(SheetRow Row, Func<Task> Action)> steps = []; // Le programme en dernier : lui seul permet de recommencer.
        if (isKeeping)
        {
            steps.Add((new($"{CopiesName} {(IsPlural ? "vont" : "va")} dans Documents", ""), async () => _folder ??= await machine.KeepCopiesAsync()));
        }

        steps.Add((new("Internet est rétabli", ""), async () =>
        {
            await machine.EnsureServiceAsync();
            await UndoAsync(UndoStep.Internet);
        }
        ));
        steps.Add((new("Les logiciels sont débloqués", ""), () => UndoAsync(UndoStep.Software)));
        steps.Add((new("Suppression du compte Examen", ""), () => UndoAsync(UndoStep.Account)));
        steps.Add((new("Suppression du programme", ""), machine.RemoveProgramAsync));

        Show("Retrait en cours", "Moins d'une minute. Ne pas éteindre le PC.", [.. steps.Select(s => s.Row)]);
        CanLeave = false;
        foreach ((SheetRow row, Func<Task> action) in steps)
        {
            bool isLast = row == steps[^1].Row;
            if (_isUndone && !isLast)
            {
                row.Picture = "coche"; // Déjà fait avant « Réessayer », et le service n'est peut-être plus là.
                continue;
            }

            row.Picture = "points";
            try
            {
                _isUndone = isLast;
                await action();
                row.Picture = "coche";
            }
            catch (Exception e) when (e is not OutOfMemoryException)
            {
                row.Picture = "croix";
                row.Text = e.Message;
                CanLeave = true;
                ShowFailure([.. steps.Select(s => s.Row)], e.Message);
                return;
            }
        }

        CanLeave = true;
        ShowDone(isKeeping);
    }

    private async Task UndoAsync(UndoStep step)
    {
        Reply reply = await machine.UndoAsync(step);
        if (!reply.Ok)
        {
            throw new InvalidOperationException(reply.Message);
        }
    }

    private void ShowDone(bool isKeeping)
    {
        List<SheetRow> rows =
        [
            new("Internet", "Il fonctionne dans toutes les sessions", "coche"),
            new("Logiciels", "Plus aucun blocage", "coche"),
            new("Compte Examen", "Supprimé", "coche"),
        ];
        if (isKeeping)
        {
            rows.Add(new SheetRow("Copies", $"Documents, dossier « {Path.GetFileName(_folder)} »", "coche")
            {
                Buttons = [new SheetButton("Ouvrir", OpenCopiesAsync, ButtonLook.Outlined) { Subject = "copies" }],
            });
        }

        Show(
            "Préau est retiré",
            "Un redémarrage efface les derniers fichiers et finit de rendre Windows comme avant.",
            rows,
            new SheetButton("Fermer", FinishAsync, ButtonLook.Soft),
            new SheetButton("Redémarrer le PC", RestartAsync));
    }

    private void ShowFailure(IReadOnlyList<SheetRow> rows, string failure)
    {
        Show(
            "Une étape n'a pas abouti",
            "Préau reste en place pour pouvoir recommencer.",
            rows,
            new SheetButton("Copier le rapport", () => machine.CopyTextAsync(CreateReport(rows, failure)), ButtonLook.Soft),
            new SheetButton("Réessayer", RunAsync));
        Note = "Redémarrer le PC, puis recommencer. Si cela continue, envoyer le rapport.";
    }

    private static string CreateReport(IReadOnlyList<SheetRow> rows, string failure)
    {
        StringBuilder text = new("Retrait de Préau");
        text.AppendLine();
        foreach (SheetRow row in rows)
        {
            text.AppendLine(CultureInfo.InvariantCulture, $"{(row.Picture == "coche" ? "OK" : row.Picture == "croix" ? "ÉCHEC" : "pas fait"),-9} {row.Title}");
        }

        return text.AppendLine(failure).ToString();
    }

    private Task OpenCopiesAsync()
    {
        machine.OpenFolder(_folder!);
        return Task.CompletedTask;
    }

    private Task RestartAsync()
    {
        machine.Restart();
        return FinishAsync();
    }
}
