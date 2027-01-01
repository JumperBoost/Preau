using System.Text.Json;
using System.Text.Json.Serialization;
using Preau.Core.Aids;

namespace Preau.Core.Settings;

/// <summary>Tout ce que l'administrateur peut régler.</summary>
public sealed record PreauSettings
{
    public const int CurrentSchema = 2;
    public const int LongestResume = 240;

    public int Schema { get; set; } = CurrentSchema;

    /// <summary>Toujours au moins un : un contrôle doit pouvoir s'ouvrir sans rien régler.</summary>
    public IReadOnlyList<Student> Students { get; set; } = [new() { Id = Student.FirstId }];

    /// <summary>Le seul élève de la version 0.1.0. Repris par <see cref="Upgrade"/>, puis toujours vide.</summary>
    public string? StudentName { get; set; }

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

    /// <summary>L'aspect de Gestion, et des écrans d'un élève qui n'a rien choisi.</summary>
    public Appearance Appearance { get; set; } = new();

    /// <summary>Les élèves qui peuvent passer un contrôle.</summary>
    [JsonIgnore]
    public IReadOnlyList<Student> ActiveStudents => [.. Students.Where(s => !s.IsRemoved)];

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
            Description = "Fractions, opérations posées, tableaux, avec calculatrice",
            Color = "#2A4FC4",
            Aids =
            [
                AidIds.SpellChecker, AidIds.Grammalecte, AidIds.LireCouleur, AidIds.PdfReader, AidIds.ReadAloud, AidIds.Magnifier,
                AidIds.CartableFantastique, AidIds.Calculator,
            ],
        },
    ];

    public Student? FindStudent(string? id) => Students.FirstOrDefault(s => s.Id == id);

    /// <summary>L'élève à qui appartient ce compte Windows.</summary>
    public Student? FindStudentOf(string? accountSid) => accountSid is null ? null : ActiveStudents.FirstOrDefault(s => s.AccountSid == accountSid);

    /// <summary>Reprend les réglages d'une version plus ancienne.</summary>
    public PreauSettings Upgrade() => Schema >= CurrentSchema
        ? this
        : this with
        {
            Schema = CurrentSchema,
            Students = [.. Students.Select((s, i) => i == 0 && s.Name.Length == 0 ? s with { Name = StudentName ?? "" } : s)],
            StudentName = null,
        };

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

        CheckStudents(problems);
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

    private void CheckStudents(List<string> problems)
    {
        if (ActiveStudents.Count == 0)
        {
            problems.Add("Il faut au moins un élève.");
        }

        if (Students.Any(s => !Student.IsId(s.Id)) || Students.DistinctBy(s => s.Id).Count() < Students.Count)
        {
            problems.Add("Deux élèves ont le même identifiant, ou un identifiant refusé.");
        }

        if (ActiveStudents.Where(s => s.AccountSid is not null).GroupBy(s => s.AccountSid).Any(g => g.Count() > 1))
        {
            problems.Add("Deux élèves ont le même compte Windows.");
        }
    }
}
