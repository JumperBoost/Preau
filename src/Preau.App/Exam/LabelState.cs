using Avalonia.Media;
using CommunityToolkit.Mvvm.ComponentModel;

namespace Preau.App.Exam;

/// <summary>L'étiquette posée sur la barre de titre : discrète si tout va bien, jaune s'il faut réagir.</summary>
internal sealed partial class LabelState : ObservableObject
{
    [ObservableProperty]
    public partial string Mode { get; set; } = "";

    [ObservableProperty]
    public partial IBrush? ModeColor { get; set; }

    [ObservableProperty]
    public partial string Text { get; private set; } = "";

    [ObservableProperty]
    public partial string? Picture { get; private set; }

    [ObservableProperty]
    public partial bool IsWarning { get; private set; }

    [ObservableProperty]
    public partial bool IsBusy { get; private set; }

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

    public void Busy(string text)
    {
        IsBusy = true;
        IsWarning = false;
        Picture = null;
        Text = text;
    }
}
