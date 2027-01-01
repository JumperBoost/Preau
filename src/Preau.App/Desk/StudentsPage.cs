using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Preau.Core.Copies;
using Preau.Core.Settings;
using Preau.Windows.Accounts;

namespace Preau.App.Desk;

/// <summary>Un compte Windows proposé à un élève. Sans SID : aucun, il n'ouvre que le compte de contrôle.</summary>
internal sealed record AccountChoice(string? Sid, string Name, bool IsSelected, IRelayCommand Command);

/// <summary>Un élève, tel que l'administrateur le règle.</summary>
internal sealed partial class StudentRow(Student student, IReadOnlyList<AccountChoice> accounts, int copies, bool canRemove, Action<string> rename) : ObservableObject
{
    public string Id => student.Id;

    public string Label => student.Label;

    /// <summary>S'enregistre quand on quitte la case.</summary>
    public string Name
    {
        get;
        set
        {
            string name = value.Trim();
            if (SetProperty(ref field, name))
            {
                rename(name);
            }
        }
    } = student.Name;

    public IReadOnlyList<AccountChoice> Accounts { get; } = accounts;

    /// <summary>« 3 copies ».</summary>
    public string CopiesText { get; } = copies switch { 0 => "Pas encore de copie", 1 => "1 copie", int n => $"{n} copies" };

    /// <summary>Il en faut toujours un.</summary>
    public bool CanRemove { get; } = canRemove;
}

/// <summary>Qui passe des contrôles sur ce PC, et avec quel compte Windows chacun retrouve ses copies.</summary>
/// <param name="openLook">Ouvre les préférences d'un élève.</param>
internal sealed partial class StudentsPage(IDesk desk, Func<PreauSettings> settings, Action<PreauSettings> save, Func<Student, Task> openLook)
    : DeskPage("Élèves", "Chacun retrouve ses copies et ses préférences depuis son compte Windows.")
{
    /// <summary>Retirés depuis l'ouverture de la page : on peut encore changer d'avis, même sans copie.</summary>
    private readonly HashSet<string> _justRemoved = [];
    private IReadOnlyList<WindowsAccount> _accounts = [];
    private Dictionary<string, int> _copies = [];
    private IReadOnlyList<string> _folders = [];

    public override string? Help => "eleves";

    public override object? Side { get; } = new TablePicture("table-eleves");

    [ObservableProperty]
    public partial IReadOnlyList<StudentRow> Students { get; private set; } = [];

    /// <summary>Retirés, mais leurs copies sont toujours là.</summary>
    [ObservableProperty]
    public partial IReadOnlyList<StudentRow> Removed { get; private set; } = [];

    public override async Task OpenAsync()
    {
        _justRemoved.Clear();
        PreauSettings current = settings();
        string[] ids = [.. current.Students.Select(s => s.Id)];
        (_accounts, IReadOnlyList<StoredCopy> copies, _folders) =
            await Task.Run(() => (desk.ListAccounts(current.AccountName), desk.ListCopies(ids), desk.ListStudentFolders()));
        _copies = copies.CountBy(c => c.StudentId).ToDictionary();
        Load();
    }

    [RelayCommand]
    private void Add() => Change(students => [.. students, new Student { Id = Student.CreateId([.. students.Select(s => s.Id), .. _folders]) }]);

    [RelayCommand]
    private Task OpenLookAsync(StudentRow row) => openLook(settings().FindStudent(row.Id)!);

    [RelayCommand]
    private void Remove(StudentRow row)
    {
        _justRemoved.Add(row.Id);
        Change(row.Id, s => s with { IsRemoved = true, AccountSid = null });
    }

    [RelayCommand]
    private void PutBack(StudentRow row) => Change(row.Id, s => s with { IsRemoved = false });

    private void Change(string id, Func<Student, Student> change) => Change(students => [.. students.Select(s => s.Id == id ? change(s) : s)]);

    private void Change(Func<IReadOnlyList<Student>, IReadOnlyList<Student>> change)
    {
        save(settings() with { Students = change(settings().Students) });
        Load();
    }

    private void Load()
    {
        PreauSettings current = settings();
        Students = [.. current.ActiveStudents.Select(s => Describe(s, current))];
        Removed = [.. current.Students.Where(s => s.IsRemoved && (_copies.ContainsKey(s.Id) || _justRemoved.Contains(s.Id))).Select(s => Describe(s, current))];
    }

    private StudentRow Describe(Student student, PreauSettings current)
    {
        // Un compte supprimé de Windows n'est plus proposé, et un compte déjà pris ne l'est pas deux fois.
        IEnumerable<WindowsAccount> free = _accounts.Where(a => a.Sid == student.AccountSid || current.FindStudentOf(a.Sid) is null);
        AccountChoice[] accounts =
        [
            new(null, "Aucun", _accounts.All(a => a.Sid != student.AccountSid), Link(student.Id, null)),
            .. free.Select(a => new AccountChoice(a.Sid, a.Name, a.Sid == student.AccountSid, Link(student.Id, a.Sid))),
        ];
        return new StudentRow(
            student,
            accounts,
            _copies.GetValueOrDefault(student.Id),
            current.ActiveStudents.Count > 1,
            Rename);

        // Sans recharger la page : la case perd le clavier parce qu'on vient de cliquer sur un bouton, qui doit rester en place.
        void Rename(string name) => save(settings() with { Students = [.. settings().Students.Select(s => s.Id == student.Id ? s with { Name = name } : s)] });
    }

    private RelayCommand Link(string id, string? sid) => new(() => Change(id, s => s with { AccountSid = sid }));
}
