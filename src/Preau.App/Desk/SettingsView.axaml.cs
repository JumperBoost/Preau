using Avalonia.Controls;
using Avalonia.Threading;

namespace Preau.App.Desk;

internal sealed partial class SettingsView : UserControl
{
    public SettingsView()
    {
        InitializeComponent();
        PasswordRow.PropertyChanged += (_, e) =>
        {
            // La ligne s'ouvre souvent sous le bas de la fenêtre.
            if (e.Property == IsVisibleProperty && PasswordRow.IsVisible)
            {
                Dispatcher.UIThread.Post(() =>
                {
                    PasswordRow.BringIntoView();
                    Password.Focus();
                });
            }
        };
    }
}
