using Preau.Core.Aids;

namespace Preau.Core.Settings;

/// <summary>Tout ce que l'administrateur peut régler.</summary>
public sealed record PreauSettings
{
    public const int CurrentSchema = 1;

    public int Schema { get; init; } = CurrentSchema;

    /// <summary>Sert à nommer les copies déposées sur la clé.</summary>
    public string StudentName { get; init; } = "";

    public string AccountName { get; init; } = "Examen";

    public IReadOnlyList<ExamMode> Modes { get; init; } = DefaultModes;

    /// <summary>Logiciels ajoutés par l'administrateur, en plus du catalogue livré.</summary>
    public IReadOnlyList<Aid> CustomAids { get; init; } = [];

    /// <summary>Durée pendant laquelle l'élève peut reprendre une copie déjà rendue.</summary>
    public int ResumeMinutes { get; init; } = 30;

    public int LowBatteryPercent { get; init; } = 15;

    public bool AutomaticUpdates { get; init; } = true;

    public static IReadOnlyList<ExamMode> DefaultModes { get; } =
    [
        new()
        {
            Id = "controle",
            Name = "Contrôle",
            Description = "Correcteur, syllabes en couleur, lecture à voix haute",
            Color = "#1F6F63",
            Aids = [AidIds.SpellChecker, AidIds.Grammalecte, AidIds.LireCouleur, AidIds.PdfReader, AidIds.ReadAloud],
        },
        new()
        {
            Id = "sans-correcteur",
            Name = "Sans correcteur",
            Description = "Pour une dictée, ou si l'orthographe est notée",
            Color = "#9A3B2E",
        },
        new()
        {
            Id = "maths",
            Name = "Maths",
            Description = "Fractions, opérations posées, tableaux, sans calculatrice",
            Color = "#2F4FA0",
            Aids =
            [
                AidIds.SpellChecker, AidIds.Grammalecte, AidIds.LireCouleur, AidIds.PdfReader, AidIds.ReadAloud,
                AidIds.CartableFantastique,
            ],
        },
    ];

    public ExamMode? FindMode(string? id) => Modes.FirstOrDefault(m => m.Id == id);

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

        if (ResumeMinutes is < 0 or > 240)
        {
            problems.Add("Le délai de reprise doit être compris entre 0 et 240 minutes.");
        }

        if (LowBatteryPercent is < 5 or > 50)
        {
            problems.Add("L'alerte de batterie doit être comprise entre 5 et 50 %.");
        }

        return problems;
    }
}
