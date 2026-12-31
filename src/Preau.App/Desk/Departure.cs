using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Preau.Core.Link;

namespace Preau.App.Desk;

/// <summary>Le passage au compte de contrôle, expliqué avant que l'écran change. Le même pour l'élève et dans Gestion.</summary>
internal sealed partial class Departure(IDesk desk, string accountName) : ObservableObject
{
    public string CurrentInitial { get; } = Environment.UserName[..1].ToUpperInvariant();

    public string AccountName => accountName;

    [ObservableProperty]
    public partial string? Problem { get; set; }

    /// <summary>L'écran de connexion s'affiche.</summary>
    public event EventHandler? Left;

    [RelayCommand]
    private async Task ContinueAsync()
    {
        // Un compte masqué doit réapparaître sur l'écran de connexion avant d'y aller, et un compte supprimé doit être refait.
        Reply reply = await desk.SendAsync(new Request { Kind = RequestKind.ShowAccount });
        if (!reply.Ok)
        {
            Problem = reply.Message;
            return;
        }

        Left?.Invoke(this, EventArgs.Empty);
        desk.ShowSignIn();
    }
}

/// <summary>« Passer en contrôle », depuis Gestion.</summary>
internal sealed class DeparturePage(Departure departure) : DeskPage("Passer en contrôle", "Un autre compte Windows, réservé aux contrôles.")
{
    public Departure Departure { get; } = departure;

    public override object? Side { get; } = new TablePicture("table-modes");

    public override Task OpenAsync()
    {
        Departure.Problem = null;
        return Task.CompletedTask;
    }
}
