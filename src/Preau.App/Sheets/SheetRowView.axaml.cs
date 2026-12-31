using Avalonia.Controls;
using Avalonia.Interactivity;

namespace Preau.App.Sheets;

internal sealed partial class SheetRowView : UserControl
{
    private SheetRow? _row;

    public SheetRowView()
    {
        InitializeComponent();
        DataContextChanged += (_, _) => Follow(DataContext as SheetRow);
    }

    protected override void OnUnloaded(RoutedEventArgs e)
    {
        Follow(null);
        base.OnUnloaded(e);
    }

    private void Follow(SheetRow? row)
    {
        _row?.PropertyChanged -= OnRowChanged;
        _row = row;
        _row?.PropertyChanged += OnRowChanged;
    }

    /// <summary>La ligne en cours reste à l'écran, même au bout d'une longue liste.</summary>
    private void OnRowChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(SheetRow.Picture) && _row?.Picture is "points" or "croix")
        {
            this.BringIntoView();
        }
    }
}
