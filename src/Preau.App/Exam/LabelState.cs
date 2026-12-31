using Avalonia.Media;
using CommunityToolkit.Mvvm.ComponentModel;

namespace Preau.App.Exam;

/// <summary>L'étiquette posée sur la barre de titre : discrète si tout va bien, jaune s'il faut réagir.</summary>
internal sealed partial class LabelState : ObservableObject
{
    public LabelState() => Clock.PropertyChanged += (_, e) =>
    {
        if (e.PropertyName == nameof(ClockState.CanUndo))
        {
            OnPropertyChanged(nameof(CanUndo));
        }
    };

    /// <summary>Le plus long des textes ordinaires, avec son heure.</summary>
    public const string WidestSaved = "Enregistré à 00 h 00";

    public const string Saving = "Enregistrement en cours";

    public ClockState Clock { get; } = new();

    [ObservableProperty]
    public partial string Mode { get; set; } = "";

    [ObservableProperty]
    public partial IBrush? ModeColor { get; set; }

    [ObservableProperty]
    public partial string Text { get; private set; } = "";

    [ObservableProperty]
    public partial string? Picture { get; private set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanUndo))]
    public partial bool IsWarning { get; private set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanUndo))]
    public partial bool IsBusy { get; private set; }

    /// <summary>« Remis à zéro, Annuler » prend un moment la place de l'heure d'enregistrement, jamais celle d'un avertissement.</summary>
    public bool CanUndo => Clock.CanUndo && !IsWarning && !IsBusy;

    public void Ready(DateTimeOffset? lastSave)
    {
        IsBusy = false;
        IsWarning = false;
        Picture = lastSave is null ? null : "coche-blanche";
        Text = lastSave is { } time ? $"Enregistré à {ExamFlow.Time(time)}" : "Prêt";
    }

    public void Warn(string picture, string text)
    {
        IsBusy = false;
        IsWarning = true;
        Picture = picture;
        Text = text;
    }

    public void Save()
    {
        IsBusy = true;
        IsWarning = false;
        Picture = null;
        Text = Saving;
    }
}
