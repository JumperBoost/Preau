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

    /// <summary>Les clés où la copie peut aller. Vide si elle est déjà arrivée sur l'une d'elles.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanDeliver), nameof(OnlyKey), nameof(Choices))]
    public partial IReadOnlyList<UsbKey> Keys { get; private set; } = [];

    public bool CanDeliver => Keys.Count > 0;

    public UsbKey? OnlyKey => Keys.Count == 1 ? Keys[0] : null;

    /// <summary>Plusieurs clés : c'est à l'élève de dire laquelle est celle du professeur.</summary>
    public IReadOnlyList<UsbKey> Choices => Keys.Count > 1 ? Keys : [];

    [ObservableProperty]
    public partial bool IsDelivered { get; private set; }

    [ObservableProperty]
    public partial bool IsIdle { get; private set; } = true;

    public void Describe(IReadOnlyList<WorkFile> files, string time) => Files = files.Count switch
    {
        0 => $"Aucun fichier, à {time}",
        1 => $"{Path.GetFileName(files[0].RelativePath)}, sur ce PC, à {time}",
        _ => $"{files.Count} fichiers, sur ce PC, à {time}",
    };

    public void Reset(IReadOnlyList<UsbKey> keys)
    {
        _done = false;
        IsDelivered = false;
        IsIdle = true;
        Title = "Contrôle terminé ?";
        SetKeys(keys);
    }

    /// <summary>Une clé vient d'être branchée ou retirée.</summary>
    public void SetKeys(IReadOnlyList<UsbKey> keys)
    {
        if (_done || !IsIdle)
        {
            return;
        }

        if (!keys.SequenceEqual(Keys))
        {
            Keys = keys;
        }

        Picture = keys.Count == 0 ? "fin-1" : "fin-2";
        (KeyTitle, KeyText) = keys.Count switch
        {
            0 => ("Pas de clé branchée", "Brancher une clé pour remettre la copie au professeur."),
            1 => ("Clé branchée", "La copie et son PDF"),
            int n => ($"{n} clés branchées", "Choisir celle du professeur."),
        };
    }

    public void Copying()
    {
        IsIdle = false;
        Keys = [];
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
        Keys = [];
        Title = "La session se ferme";
    }
}
