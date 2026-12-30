using Avalonia.Controls;
using Avalonia.Markup.Xaml;

namespace Preau.App.Exam;

internal sealed partial class LabelView : UserControl
{
    public LabelView() => AvaloniaXamlLoader.Load(this);
}
