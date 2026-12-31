using Avalonia.Controls;

namespace Preau.App.Desk;

internal sealed partial class KitView : UserControl
{
    public KitView()
    {
        InitializeComponent();
        Adding.PropertyChanged += (_, e) =>
        {
            // La question est en haut de la pochette, même si l'on regardait le bas.
            if (e.Property == IsVisibleProperty && Adding.IsVisible)
            {
                Scroll.ScrollToHome();
            }
        };
    }
}
