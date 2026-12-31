using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace Preau.App.Sheets;

/// <summary>Un bouton d'une ligne ou du bas de la feuille.</summary>
internal sealed partial class SheetButton(string label, Func<Task> action, ButtonLook look = ButtonLook.Plain) : ObservableObject
{
    public string Label { get; } = label;

    /// <summary>« Installer, Grammalecte » : un lecteur d'écran ne voit pas à quelle ligne appartient le bouton.</summary>
    public string SpokenName => Subject is null ? Label : $"{Label}, {Subject}";

    public string? Subject { get; init; }

    public IAsyncRelayCommand Command { get; } = new AsyncRelayCommand(action);

    public bool IsSoft => look == ButtonLook.Soft;

    public bool IsOutlined => look is ButtonLook.Outlined or ButtonLook.Choice;

    /// <summary>Pour un choix entre plusieurs boutons : celui-ci est surligné.</summary>
    [ObservableProperty]
    public partial bool IsSelected { get; set; }
}

internal enum ButtonLook
{
    Plain,
    Soft,
    Outlined,
    Choice,
}

/// <summary>Une ligne de la feuille : un signe dans la marge, un nom, une phrase, et parfois des boutons.</summary>
internal sealed partial class SheetRow(string title, string text, string? picture = null) : ObservableObject
{
    [ObservableProperty]
    public partial string? Picture { get; set; } = picture;

    [ObservableProperty]
    public partial string Title { get; set; } = title;

    [ObservableProperty]
    public partial string Text { get; set; } = text;

    [ObservableProperty]
    public partial IReadOnlyList<SheetButton> Buttons { get; set; } = [];

    /// <summary>Null : pas de case à cocher.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasCheck))]
    public partial bool? IsChecked { get; set; }

    public bool HasCheck => IsChecked is not null;

    /// <summary>La phrase à montrer une fois la ligne réussie, si elle n'est pas celle d'avant.</summary>
    public string? Outcome { get; set; }

    /// <summary>Null : pas de case pour un mot de passe.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasPassword))]
    public partial string? Password { get; set; }

    public bool HasPassword => Password is not null;
}

/// <summary>Une étape de la colonne de gauche.</summary>
internal sealed partial class SheetStep(int number, string name) : ObservableObject
{
    public string Number { get; } = number.ToString(System.Globalization.CultureInfo.InvariantCulture);

    public string Name { get; } = name;

    [ObservableProperty]
    public partial bool IsDone { get; set; }

    [ObservableProperty]
    public partial bool IsCurrent { get; set; }
}
