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

    /// <summary>Avant le premier enregistrement.</summary>
    public const string NotSavedYet = "Prêt";

    /// <summary>La place gardée ensuite, à toute heure.</summary>
    public const string WidestSaved = "Enregistré à 00 h 00";

    public ClockState Clock { get; } = new();

    /// <summary>L'étiquette s'élargit à ce moment-là, une seule fois : une place gardée dès le début se verrait vide.</summary>
    [ObservableProperty]
    public partial bool IsSaved { get; private set; }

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
        IsSaved = lastSave is not null;
        Picture = IsSaved ? "coche-blanche" : null;
        Text = lastSave is { } time ? $"Enregistré à {ExamFlow.Time(time)}" : NotSavedYet;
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
        Text = "Enregistrement…";
    }
}
