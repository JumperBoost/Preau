using CommunityToolkit.Mvvm.Input;

namespace Preau.App.Exam;

/// <summary>Un signe dans la marge, une phrase, une explication, une ou deux actions.</summary>
internal sealed class Message
{
    public required string Picture { get; init; }

    public required string Title { get; init; }

    public required string Text { get; init; }

    public required string Primary { get; init; }

    public string? Secondary { get; init; }

    public required IAsyncRelayCommand PrimaryCommand { get; init; }

    public IAsyncRelayCommand? SecondaryCommand { get; init; }

    public static Message Create(string picture, string title, string text, (string Label, Func<Task> Action) primary, (string Label, Func<Task> Action)? secondary = null) =>
        new()
        {
            Picture = picture,
            Title = title,
            Text = text,
            Primary = primary.Label,
            PrimaryCommand = new AsyncRelayCommand(primary.Action),
            Secondary = secondary?.Label,
            SecondaryCommand = secondary is { } s ? new AsyncRelayCommand(s.Action) : null,
        };
}
