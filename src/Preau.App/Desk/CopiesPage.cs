using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Preau.Core.Copies;
using Preau.Core.Link;
using Preau.Core.Settings;

namespace Preau.App.Desk;

internal sealed record CopyMonth(string Name, IReadOnlyList<CopyRow> Copies);

internal sealed partial class CopyRow(CopyCard card) : ObservableObject
{
    public CopyCard Card { get; } = card;

    [ObservableProperty]
    public partial bool IsSelected { get; set; }
}

/// <summary>Un bouton pour ne voir que les copies d'un élève. Sans identifiant : toutes.</summary>
internal sealed record StudentFilter(string? StudentId, string Label, bool IsSelected);

/// <summary>Les copies gardées et la corbeille. Dans Gestion, celles de tous les élèves ; chez l'élève, les siennes.</summary>
/// <param name="students">Les élèves dont on peut voir les copies ici.</param>
/// <param name="canErase">Vrai dans Gestion : elle seule supprime pour de bon une copie de la corbeille.</param>
internal sealed partial class CopiesPage(string title, IDesk desk, Func<PreauSettings> settings, Func<IReadOnlyList<Student>> students, bool canErase)
    : DeskPage(title, KeptText)
{
    private const string KeptText = "Elles restent sur ce PC, même après la copie sur une clé.";

    private static readonly string TrashPageText = $"Une copie supprimée y reste {CopyLibrary.TrashDelay.Days} jours.";

    private readonly string _keptTitle = title;
    private string? _filter;

    /// <summary>Le retour de cette page, pendant que la corbeille, ouverte depuis elle, a le sien.</summary>
    private (IRelayCommand Command, string Text)? _back;

    public override string? Help => "copies";

    public override object? Side => this;

    [ObservableProperty]
    public partial IReadOnlyList<CopyMonth> Months { get; private set; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(TrashDates))]
    public partial CopyCard? Selected { get; private set; }

    /// <summary>Ce qui vient de se passer.</summary>
    [ObservableProperty]
    public partial string? Note { get; private set; }

    /// <summary>Plusieurs clés sont branchées : c'est à la personne de dire laquelle.</summary>
    [ObservableProperty]
    public partial IReadOnlyList<UsbKey> Keys { get; private set; } = [];

    /// <summary>La page dit à quoi elle servira, plutôt que de rester vide.</summary>
    [ObservableProperty]
    public partial bool IsEmpty { get; private set; }

    /// <summary>Vide s'il n'y a qu'un élève.</summary>
    [ObservableProperty]
    public partial IReadOnlyList<StudentFilter> Filters { get; private set; } = [];

    /// <summary>Les copies supprimées sont à l'écran, à la place des autres.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanAct), nameof(CanRestore), nameof(DeleteTitle), nameof(DeleteText))]
    public partial bool IsTrash { get; private set; }

    /// <summary>« Corbeille, 2 copies », ou null si elle est vide.</summary>
    [ObservableProperty]
    public partial string? TrashText { get; private set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanAct), nameof(CanRestore))]
    public partial bool IsDeleting { get; private set; }

    public bool CanAct => !IsTrash && !IsDeleting;

    public bool CanRestore => IsTrash && !IsDeleting;

    public bool CanErase { get; } = canErase;

    public string DeleteTitle => IsTrash ? "Supprimer définitivement ?" : "Supprimer cette copie ?";

    public string DeleteText => IsTrash ? "Elle ne pourra plus être récupérée." : $"Elle attendra {CopyLibrary.TrashDelay.Days} jours dans la corbeille.";

    /// <summary>Le jour où elle a été supprimée, et celui où elle disparaîtra.</summary>
    public string? TrashDates => Selected?.Copy.Record.Deleted is { } time
        ? $"Supprimée le {CopyCard.Day(time.LocalDateTime)}.\nGardée jusqu'au {CopyCard.Day(time.LocalDateTime + CopyLibrary.TrashDelay)}."
        : null;

    public override Task OpenAsync() => OpenAsync(isTrash: false, null);

    public Task SelectAsync(StoredCopy copy) => OpenAsync(isTrash: false, copy);

    public Task OpenTrashAsync() => OpenAsync(isTrash: true, null);

    private Task OpenAsync(bool isTrash, StoredCopy? wanted)
    {
        (IsTrash, _filter, _back) = (isTrash, null, null);
        return LoadAsync(wanted);
    }

    [RelayCommand]
    private void Select(CopyRow row)
    {
        foreach (CopyRow other in Months.SelectMany(m => m.Copies))
        {
            other.IsSelected = other == row;
        }

        Selected = row.Card;
        Note = null;
        Keys = [];
        IsDeleting = false;
    }

    [RelayCommand]
    private Task FilterAsync(StudentFilter filter)
    {
        _filter = filter.StudentId;
        return LoadAsync(Selected?.Copy);
    }

    [RelayCommand]
    private Task ShowTrashAsync()
    {
        IsTrash = true;
        _back = (Back!, BackText);
        Place(LeaveTrashCommand, "Retour aux copies");
        return LoadAsync(null);
    }

    [RelayCommand]
    private Task LeaveTrashAsync()
    {
        IsTrash = false;
        return LoadAsync(null);
    }

    [RelayCommand]
    private void Open() => desk.OpenCopy(Selected!.Copy);

    [RelayCommand]
    private async Task DeliverAsync()
    {
        IReadOnlyList<UsbKey> keys = await desk.ListKeysAsync();
        if (keys.Count == 1)
        {
            await DeliverToAsync(keys[0]);
            return;
        }

        Keys = keys;
        Note = keys.Count == 0 ? "Brancher une clé, puis recommencer." : "Plusieurs clés sont branchées. Choisir la bonne.";
    }

    [RelayCommand]
    private async Task DeliverToAsync(UsbKey key)
    {
        StoredCopy copy = Selected!.Copy;
        Keys = [];
        Note = "Copie en cours, ne pas retirer la clé.";
        DeliveryResult result = await desk.DeliverAsync(key, copy, settings().FindStudent(copy.StudentId)?.Name ?? "");
        if (result.Succeeded)
        {
            await SendAsync(RequestKind.CopyDelivered, copy);
            await LoadAsync(Selected?.Copy);
        }

        Note = result.Problem switch
        {
            DeliveryProblem.None => "Copiée et relue. La clé peut être retirée.",
            DeliveryProblem.KeyFull => "La clé est pleine.",
            DeliveryProblem.KeyRemoved => "La clé a été retirée trop tôt.",
            DeliveryProblem.KeyProtected => "La clé est protégée en écriture.",
            _ => "La copie n'est pas arrivée sur la clé.",
        };
    }

    [RelayCommand]
    private void AskDelete()
    {
        (Note, Keys) = (null, []);
        IsDeleting = true;
    }

    [RelayCommand]
    private void KeepCopy() => IsDeleting = false;

    [RelayCommand]
    private Task DeleteAsync() => IsTrash
        ? MoveAsync(RequestKind.EraseCopy, "La copie est supprimée définitivement.")
        : MoveAsync(RequestKind.DeleteCopy, "La copie est dans la corbeille.");

    [RelayCommand]
    private Task RestoreAsync() => MoveAsync(RequestKind.RestoreCopy, "La copie est revenue avec les autres.");

    private async Task MoveAsync(RequestKind kind, string done)
    {
        CopyCard moved = Selected!;
        Reply reply = await SendAsync(kind, moved.Copy);
        if (reply.Ok)
        {
            await LoadAsync(Selected == moved ? null : Selected?.Copy);
        }

        IsDeleting = false;
        Note = reply.Ok ? done : reply.Message;
    }

    private Task<Reply> SendAsync(RequestKind kind, StoredCopy copy) =>
        desk.SendAsync(new Request { Kind = kind, StudentId = copy.StudentId, CopyFolder = copy.Folder });

    /// <summary>Un clic fait pendant la lecture compte : revenir à une autre copie ferait supprimer la mauvaise.</summary>
    /// <param name="wanted">La copie à montrer, si elle est toujours là. Sinon, la plus récente.</param>
    private async Task LoadAsync(StoredCopy? wanted)
    {
        CopyCard? before = Selected;
        PreauSettings current = settings();
        string[] ids = [.. students().Select(s => s.Id)];
        (IReadOnlyList<StoredCopy> kept, IReadOnlyList<StoredCopy> deleted) =
            await Task.Run(() => (desk.ListCopies(ids), desk.ListDeletedCopies(ids)));
        if (Selected != before)
        {
            wanted = Selected?.Copy;
        }

        TrashText = DescribeTrash(deleted.Count);
        IsTrash &= deleted.Count > 0;
        (Title, Text) = IsTrash ? ("Corbeille", TrashPageText) : (_keptTitle, KeptText);
        if (!IsTrash && _back is { } back)
        {
            Place(back.Command, back.Text);
            _back = null;
        }

        IReadOnlyList<StoredCopy> shown = IsTrash ? deleted : kept;
        LoadFilters(current, shown);
        CopyRow[] rows = [.. shown.Where(c => _filter is null || c.StudentId == _filter).Select((c, i) => new CopyRow(new CopyCard(c, current, i, Filters.Count > 0)))];
        Months = [.. rows.GroupBy(r => r.Card.Month).Select(g => new CopyMonth(g.Key, [.. g]))];
        IsEmpty = rows.Length == 0;
        (Selected, Note, Keys, IsDeleting) = (null, null, [], false);
        if ((rows.FirstOrDefault(r => r.Card.Copy.Folder == wanted?.Folder && r.Card.Copy.StudentId == wanted.StudentId) ?? rows.FirstOrDefault()) is { } row)
        {
            Select(row);
        }
    }

    /// <returns>Null si elle est vide : rien à y chercher.</returns>
    public static string? DescribeTrash(int copies) => copies switch { 0 => null, 1 => "Corbeille, 1 copie", int n => $"Corbeille, {n} copies" };

    /// <summary>Un élève retiré garde son bouton tant qu'il a des copies.</summary>
    private void LoadFilters(PreauSettings settings, IReadOnlyList<StoredCopy> copies)
    {
        Student[] shown = [.. settings.Students.Where(s => students().Contains(s) && (!s.IsRemoved || copies.Any(c => c.StudentId == s.Id)))];
        if (shown.Length < 2)
        {
            (Filters, _filter) = ([], null);
            return;
        }

        if (shown.All(s => s.Id != _filter))
        {
            _filter = null;
        }

        Filters = [new(null, "Tous", _filter is null), .. shown.Select(s => new StudentFilter(s.Id, s.Label, s.Id == _filter))];
    }
}
