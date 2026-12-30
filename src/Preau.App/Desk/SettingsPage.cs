using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Preau.Core.Link;
using Preau.Core.Settings;

namespace Preau.App.Desk;

/// <summary>Les réglages. Chaque changement s'applique tout de suite, il n'y a rien à valider.</summary>
internal sealed partial class SettingsPage(IDesk desk, Func<PreauSettings> settings, Action<PreauSettings> save)
    : DeskPage("Réglages", "Ils changent les écrans de Préau, jamais la copie.")
{
    public override string Picture => "table-reglages";

    public LookEditor Look { get; } = new(() => settings().Appearance, look => save(settings() with { Appearance = look }));

    public bool IsAccountHidden => settings().HideAccount;

    public bool IsAccountShown => !IsAccountHidden;

    public bool AutomaticUpdates
    {
        get => settings().AutomaticUpdates;
        set => Change(settings() with { AutomaticUpdates = value });
    }

    public string StudentName
    {
        get => settings().StudentName;
        set => Change(settings() with { StudentName = value.Trim() });
    }

    [ObservableProperty]
    public partial bool IsChangingPassword { get; private set; }

    [ObservableProperty]
    public partial string Password { get; set; } = "";

    [ObservableProperty]
    public partial string? Note { get; private set; }

    public override Task OpenAsync()
    {
        IsChangingPassword = false;
        Note = null;
        return Task.CompletedTask;
    }

    [RelayCommand]
    private void ShowAccount() => Change(settings() with { HideAccount = false });

    [RelayCommand]
    private void HideAccount() => Change(settings() with { HideAccount = true });

    [RelayCommand]
    private void AskPassword()
    {
        Password = "";
        Note = null;
        IsChangingPassword = true;
    }

    [RelayCommand]
    private async Task SavePasswordAsync()
    {
        Reply reply = await desk.SendAsync(new Request { Kind = RequestKind.SetPassword, Password = Password.Length == 0 ? null : Password });
        Note = !reply.Ok ? reply.Message : Password.Length == 0 ? "Le compte Examen s'ouvre sans mot de passe." : "Le mot de passe est changé.";
        Password = "";
        IsChangingPassword = false;
    }

    [RelayCommand]
    private void Cancel() => IsChangingPassword = false;

    [RelayCommand]
    private void Remove() => desk.StartRemoval();

    private void Change(PreauSettings changed)
    {
        save(changed);
        OnPropertyChanged("");
    }
}
