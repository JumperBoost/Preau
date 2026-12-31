using Avalonia.Controls;
using Avalonia.Media;

namespace Preau.App.Desk;

internal sealed partial class ModesView : UserControl
{
    public ModesView()
    {
        InitializeComponent();
        Scroll.ScrollChanged += (_, _) => Names.RenderTransform = new TranslateTransform(0, Math.Max(0, Scroll.Offset.Y - Names.Bounds.Y));
    }
}
