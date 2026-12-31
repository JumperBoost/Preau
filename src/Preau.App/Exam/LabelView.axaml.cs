using Avalonia.Controls;

namespace Preau.App.Exam;

internal sealed partial class LabelView : UserControl
{
    public LabelView() => InitializeComponent();

    /// <summary>La largeur ordinaire. Un avertissement plus long déborde à droite, sans déplacer le reste.</summary>
    public double UsualWidth => Bounds.Width - Math.Max(0, Status.Bounds.Width - Kept.Bounds.Width);
}
