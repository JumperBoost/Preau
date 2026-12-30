using Avalonia.Controls;
using Avalonia.Media;

namespace Preau.App.Desk;

internal sealed partial class LookView : UserControl
{
    public LookView() => InitializeComponent();

    /// <summary>Le bouton montre la police qu'il propose.</summary>
    public static FontFamily OpenDyslexic => Fonts.OpenDyslexic;
}
