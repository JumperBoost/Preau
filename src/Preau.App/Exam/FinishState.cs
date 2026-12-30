using CommunityToolkit.Mvvm.ComponentModel;
using Preau.Core.Copies;

namespace Preau.App.Exam;

/// <summary>L'écran de fin : la copie est gardée, la clé est facultative.</summary>
internal sealed partial class FinishState : ObservableObject
{
    private bool _done;

    [ObservableProperty]
    public partial string Title { get; private set; } = "";

    [ObservableProperty]
    public partial string Files { get; private set; } = "";

    [ObservableProperty]
    public partial string Picture { get; private set; } = "fin-1";

    [ObservableProperty]
    public partial string KeyTitle { get; private set; } = "";

    [ObservableProperty]
    public partial string KeyText { get; private set; } = "";

    /// <summary>Une clé est branchée et la copie n'y est pas encore.</summary>
    [ObservableProperty]
    public partial bool CanDeliver { get; private set; }

    [ObservableProperty]
    public partial bool IsDelivered { get; private set; }

    [ObservableProperty]
    public partial bool IsIdle { get; private set; } = true;

    public void Describe(IReadOnlyList<WorkFile> files, string time) => Files = files.Count switch
    {
        0 => $"Aucun texte, à {time}",
        1 => $"{Path.GetFileName(files[0].RelativePath)}, sur ce PC, à {time}",
        _ => $"{files.Count} fichiers, sur ce PC, à {time}",
    };

    public void Reset(UsbKey? key)
    {
        _done = false;
        IsDelivered = false;
        IsIdle = true;
        Title = "Contrôle terminé ?";
        SetKey(key);
    }

    /// <summary>Une clé vient d'être branchée ou retirée.</summary>
    public void SetKey(UsbKey? key)
    {
        if (_done || !IsIdle)
        {
            return;
        }

        CanDeliver = key is not null;
        Picture = key is null ? "fin-1" : "fin-2";
        KeyTitle = key is null ? "Pas de clé branchée" : "Clé branchée";
        KeyText = key is null ? "Brancher une clé pour remettre la copie au professeur." : "La copie et son PDF";
    }

    public void Copying()
    {
        IsIdle = false;
        CanDeliver = false;
        Title = "La copie part sur la clé";
        Picture = "fin-3";
        KeyTitle = "Laisser la clé branchée";
        KeyText = "Copie, puis vérification";
    }

    public void Delivered()
    {
        _done = true;
        IsIdle = true;
        IsDelivered = true;
        Title = "La clé est prête";
        Picture = "fin-4";
        KeyTitle = "La copie et son PDF y sont";
        KeyText = "Copie vérifiée. La clé peut être retirée.";
    }

    public void Closing()
    {
        IsIdle = false;
        CanDeliver = false;
        Title = "La session se ferme";
    }
}
