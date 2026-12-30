using Avalonia.Controls;

namespace Preau.App.Desk;

/// <summary>Une copie, sa date, et si elle est sur une clé. Tout se clique.</summary>
internal sealed partial class CopyButton : Button
{
    public CopyButton() => InitializeComponent();

    protected override Type StyleKeyOverride => typeof(Button);
}
