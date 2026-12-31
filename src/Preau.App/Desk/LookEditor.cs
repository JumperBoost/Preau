using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Preau.Core.Settings;

namespace Preau.App.Desk;

/// <summary>Police, espacement et thème : les mêmes boutons dans Gestion et chez l'élève.</summary>
internal sealed partial class LookEditor(Func<Appearance> look, Action<Appearance> change) : ObservableObject
{
    public bool IsLuciole => look().Font == FontChoice.Luciole;

    public bool IsOpenDyslexic => look().Font == FontChoice.OpenDyslexic;

    public bool IsLight => look().Theme == ThemeChoice.Light;

    public bool IsDark => look().Theme == ThemeChoice.Dark;

    public bool IsLikeWindows => look().Theme == ThemeChoice.Windows;

    public bool IsSpaced
    {
        get => look().SpacedText;
        set => Apply(look() with { SpacedText = value });
    }

    [RelayCommand]
    private void SetFont(FontChoice font) => Apply(look() with { Font = font });

    [RelayCommand]
    private void SetTheme(ThemeChoice theme) => Apply(look() with { Theme = theme });

    /// <summary>D'autres choix que les siens viennent d'être chargés.</summary>
    public void Reload() => OnPropertyChanged("");

    private void Apply(Appearance changed)
    {
        change(changed);
        OnPropertyChanged("");
    }
}
