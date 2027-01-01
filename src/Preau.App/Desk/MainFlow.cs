using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Preau.Core.Settings;

namespace Preau.App.Desk;

/// <summary>
/// La fenêtre de Préau : l'espace d'un élève, ou Gestion. Un administrateur qui est aussi un élève a les deux, chacun dans son
/// onglet. Windows ne donne ses droits qu'à un programme qui démarre : depuis l'espace de l'élève, Gestion ouvre une autre fenêtre.
/// </summary>
internal sealed partial class MainFlow : ObservableObject
{
    private readonly IDesk _desk;
    private readonly bool _isAdministrator;

    /// <param name="management">Null si Préau n'a pas les droits d'administrateur.</param>
    /// <param name="isAdministrator">La personne peut les demander.</param>
    /// <param name="applyAppearance">Change l'aspect de la fenêtre. Chaque onglet a le sien.</param>
    public MainFlow(IDesk desk, StudentFlow student, DeskFlow? management, bool isAdministrator, Action<Appearance> applyAppearance)
    {
        _desk = desk;
        _isAdministrator = isAdministrator;
        (Student, Management, IsManaging) = (student, management, management is not null);
        management?.Saved += (_, _) =>
        {
            student.Load();
            OnPropertyChanged(nameof(HasTabs));
        };
        student.PropertyChanged += (_, e) => ShowLook(e.PropertyName == nameof(PagedFlow.Look) && IsStudent);
        management?.PropertyChanged += (_, e) => ShowLook(e.PropertyName == nameof(PagedFlow.Look) && IsManaging);
        PropertyChanged += (_, e) => ShowLook(e.PropertyName == nameof(Current));
        ShowLook(true);

        void ShowLook(bool hasChanged)
        {
            if (hasChanged)
            {
                applyAppearance(Current.Look);
            }
        }
    }

    public StudentFlow Student { get; }

    public DeskFlow? Management { get; }

    /// <summary>Gestion peut relier ce compte à un élève : l'onglet arrive aussitôt.</summary>
    public bool HasTabs => Management is null ? _isAdministrator : Student.HasStudent;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Current), nameof(IsStudent))]
    public partial bool IsManaging { get; private set; }

    public bool IsStudent => !IsManaging;

    public PagedFlow Current => IsManaging ? Management! : Student;

    /// <summary>Gestion s'ouvre dans une autre fenêtre : celle-ci n'a plus lieu d'être.</summary>
    public event EventHandler? Replaced;

    public Task RefreshAsync() => Current.RefreshAsync();

    [RelayCommand]
    private Task ShowStudentAsync()
    {
        IsManaging = false;
        return RefreshAsync();
    }

    [RelayCommand]
    private Task ShowManagementAsync()
    {
        if (Management is not null)
        {
            IsManaging = true;
            return RefreshAsync();
        }

        if (_desk.StartManagement())
        {
            Replaced?.Invoke(this, EventArgs.Empty);
        }

        return Task.CompletedTask;
    }

    /// <summary>L'élève a la sienne : elle ne parle pas de ce qui se règle dans Gestion.</summary>
    [RelayCommand]
    private Task OpenHelpAsync() => _desk.OpenHelpAsync(HelpAddress.Write(IsManaging ? "gestion" : "eleve", Current.Page?.Help, Current.Look));
}
