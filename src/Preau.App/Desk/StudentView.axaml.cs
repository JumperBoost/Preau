using Avalonia.Controls;
using Avalonia.Data.Converters;

namespace Preau.App.Desk;

internal sealed partial class StudentView : UserControl
{
    private const double TopMargin = 36;

    public StudentView() => InitializeComponent();

    /// <summary>La feuille descend jusqu'en bas de la fenêtre, sans faire défiler l'écran pour sa seule marge.</summary>
    public static FuncValueConverter<double, double> BelowMargin { get; } = new(height => Math.Max(0, height - TopMargin));
}
