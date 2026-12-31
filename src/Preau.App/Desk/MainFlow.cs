using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace Preau.App.Desk;

/// <summary>
/// La fenêtre de Préau : l'espace de l'élève, et Gestion à côté pour un administrateur. Windows ne donne ses droits qu'à un
/// programme qui démarre : ouvrir l'onglet Gestion depuis une session d'élève administrateur ouvre donc une autre fenêtre.
/// </summary>
/// <param name="management">Null si Préau n'a pas les droits d'administrateur.</param>
/// <param name="hasTabs">Faux pour un compte standard, qui ne voit que l'espace de l'élève.</param>
internal sealed partial class MainFlow(IDesk desk, StudentFlow student, DeskFlow? management, bool hasTabs) : ObservableObject
{
    public StudentFlow Student { get; } = student;

    public DeskFlow? Management { get; } = management;

    public bool HasTabs { get; } = hasTabs;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Current), nameof(IsStudent))]
    public partial bool IsManaging { get; private set; } = management is not null;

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

        if (desk.StartManagement())
        {
            Replaced?.Invoke(this, EventArgs.Empty);
        }

        return Task.CompletedTask;
    }
}
