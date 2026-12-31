using System.Text.Json;
using Preau.Core.Aids;

namespace Preau.Core.Settings;

/// <summary>Tout ce que l'administrateur peut régler.</summary>
public sealed record PreauSettings
{
    public const int CurrentSchema = 1;
    public const int LongestResume = 240;

    public int Schema { get; set; } = CurrentSchema;

    /// <summary>Sert à nommer les copies déposées sur la clé.</summary>
    public string StudentName { get; set; } = "";

    public string AccountName { get; set; } = "Examen";

    public IReadOnlyList<ExamMode> Modes { get; set; } = DefaultModes;

    /// <summary>Logiciels ajoutés par l'administrateur, en plus du catalogue livré.</summary>
    public IReadOnlyList<Aid> CustomAids { get; set; } = [];

    /// <summary>Durée pendant laquelle l'élève peut reprendre une copie déjà rendue.</summary>
    public int ResumeMinutes { get; set; } = 30;

    public int LowBatteryPercent { get; set; } = 15;

    public bool AutomaticUpdates { get; set; } = true;

    /// <summary>Le compte n'est pas sur l'écran de connexion : l'élève l'ouvre depuis sa session.</summary>
    public bool HideAccount { get; set; }

    public Appearance Appearance { get; set; } = new();

    public static IReadOnlyList<ExamMode> DefaultModes { get; } =
    [
        new()
        {
            Id = "controle",
            Name = "Contrôle",
            Description = "Correcteur, syllabes en couleur, lecture à voix haute",
            Color = "#0E7C66",
            Aids = [AidIds.SpellChecker, AidIds.Grammalecte, AidIds.LireCouleur, AidIds.PdfReader, AidIds.ReadAloud, AidIds.Magnifier],
        },
        new()
        {
            Id = "sans-correcteur",
            Name = "Sans correcteur",
            Description = "Pour une dictée, ou si l'orthographe est notée",
            Color = "#B4530A",
        },
        new()
        {
            Id = "maths",
            Name = "Maths",
            Description = "Fractions, opérations posées, tableaux, sans calculatrice",
            Color = "#2A4FC4",
            Aids =
            [
                AidIds.SpellChecker, AidIds.Grammalecte, AidIds.LireCouleur, AidIds.PdfReader, AidIds.ReadAloud, AidIds.Magnifier,
                AidIds.CartableFantastique,
            ],
        },
    ];

    public ExamMode? FindMode(string? id) => Modes.FirstOrDefault(m => m.Id == id);

    /// <summary>Les mêmes aides dans les mêmes modes ? Si oui, LibreOffice n'a pas à être préparé de nouveau.</summary>
    public bool HasSameModes(PreauSettings other)
    {
        static string Write(PreauSettings settings) => JsonSerializer.Serialize(
            new PreauSettings { Modes = settings.Modes, CustomAids = settings.CustomAids },
            PreauJsonContext.Default.PreauSettings);
        return Write(this) == Write(other);
    }

    /// <summary>Liste les réglages impossibles à appliquer, en phrases pour l'administrateur.</summary>
    public IReadOnlyList<string> Validate(AidCatalog builtin)
    {
        List<string> problems = [];
        AidCatalog catalog = builtin;
        try
        {
            catalog = builtin.With(CustomAids);
        }
        catch (InvalidDataException e)
        {
            problems.Add(e.Message);
        }

        if (Schema > CurrentSchema)
        {
            problems.Add("Ces réglages viennent d'une version plus récente de Préau.");
        }

        if (Modes.Count == 0)
        {
            problems.Add("Il faut au moins un mode.");
        }

        foreach (IGrouping<string, ExamMode> group in Modes.GroupBy(m => m.Id).Where(g => g.Count() > 1))
        {
            problems.Add($"Deux modes portent le même identifiant : « {group.Key} ».");
        }

        foreach (ExamMode mode in Modes)
        {
            if (string.IsNullOrWhiteSpace(mode.Name))
            {
                problems.Add("Un mode n'a pas de nom.");
            }

            foreach (string aid in mode.Aids.Where(a => catalog.Find(a) is null))
            {
                problems.Add($"Le mode « {mode.Name} » utilise une aide inconnue : « {aid} ».");
            }
        }

        if (ResumeMinutes is < 0 or > LongestResume)
        {
            problems.Add($"Le délai de reprise doit être compris entre 0 et {LongestResume} minutes.");
        }

        if (LowBatteryPercent is < 5 or > 50)
        {
            problems.Add("L'alerte de batterie doit être comprise entre 5 et 50 %.");
        }

        return problems;
    }
}
