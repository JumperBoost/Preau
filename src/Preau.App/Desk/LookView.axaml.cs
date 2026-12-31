using Avalonia.Controls;
using Preau.Core.Settings;

namespace Preau.App.Desk;

internal sealed partial class LookView : UserControl
{
    public LookView()
    {
        InitializeComponent();

        // Chaque bouton montre la police qu'il propose, quelle que soit celle de l'écran.
        Fonts.Use(LucioleButton.Resources, FontChoice.Luciole, isSpaced: false);
        Fonts.Use(DyslexicButton.Resources, FontChoice.OpenDyslexic, isSpaced: false);
    }
}
