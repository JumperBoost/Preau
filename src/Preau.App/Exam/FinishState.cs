using CommunityToolkit.Mvvm.ComponentModel;
using Preau.Core.Copies;

namespace Preau.App.Exam;

/// <summary>L'écran de fin : la copie est gardée, la clé est facultative.</summary>
internal sealed partial class FinishState : ObservableObject
{
    private bool _done;
    private string _content = "";
    private bool _isEmpty;
    private bool _isSingle;

    [ObservableProperty]
    public partial string Title { get; private set; } = "";

    [ObservableProperty]
    public partial string SavedTitle { get; private set; } = "";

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

    /// <summary>Dit ce qui part vraiment : un fichier du Bloc-notes n'a pas de PDF, et il peut y avoir plusieurs copies.</summary>
    public void Describe(SavedWork work, string time)
    {
        (int files, int pdfs) = (work.Files.Count, work.Pdfs.Count);
        SavedTitle = files == 0 ? "Pas de copie" : "La copie est enregistrée";
        Files = files switch
        {
            0 => "Rien n'a été écrit pendant ce contrôle",
            1 => $"{Path.GetFileName(work.Files[0].RelativePath)}, sur ce PC, à {time}",
            _ => $"{files} fichiers, sur ce PC, à {time}",
        };
        _isEmpty = files == 0;
        _isSingle = files == 1 && pdfs == 0;
        _content = (files, pdfs) switch
        {
            (1, 0) => "La copie",
            (1, _) => "La copie et son PDF",
            (_, 0) => $"Les {files} fichiers",
            _ => $"Les {files} fichiers et {pdfs} PDF",
        };
    }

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

        if (_isEmpty)
        {
            (Keys, Picture, KeyTitle, KeyText) = ([], "fin-1", "Rien à copier sur une clé", "La session peut être fermée.");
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
            1 => ("Clé branchée", _content),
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
        KeyTitle = _isSingle ? $"{_content} y est" : $"{_content} y sont";
        KeyText = "Copie vérifiée. La clé peut être retirée.";
    }

    public void Closing()
    {
        IsIdle = false;
        Keys = [];
        Title = "La session se ferme";
    }
}
