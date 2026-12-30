using Avalonia;
using Avalonia.Controls;

namespace Preau.App.Desk;

internal sealed partial class KeyMark : UserControl
{
    public static readonly StyledProperty<bool> IsOnPaperProperty = AvaloniaProperty.Register<KeyMark, bool>(nameof(IsOnPaper));

    public KeyMark() => InitializeComponent();

    /// <summary>Sur une feuille plutôt que sur la table : la coche prend la couleur du stylo.</summary>
    public bool IsOnPaper
    {
        get => GetValue(IsOnPaperProperty);
        set => SetValue(IsOnPaperProperty, value);
    }
}
