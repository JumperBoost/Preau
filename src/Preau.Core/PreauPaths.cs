namespace Preau.Core;

/// <summary>Où Préau range ses fichiers.</summary>
public sealed class PreauPaths(string data, string program)
{
    public static PreauPaths Default { get; } = new(
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "Preau"),
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Preau"));

    public string Data { get; } = data;

    public string Program { get; } = program;

    public string App => Path.Combine(Program, "Preau.exe");

    public string Service => Path.Combine(Program, "PreauService.exe");

    public string AccountPicture => Path.Combine(Program, "compte.png");

    /// <summary>Ce que Windows épingle à la barre des tâches du compte de contrôle.</summary>
    public string Taskbar => Path.Combine(Program, "barre-des-taches.xml");

    public string Help => Path.Combine(Program, "Aide");

    public string Settings => Path.Combine(Data, "reglages.json");

    /// <summary>Un dossier par élève, que lui seul et les administrateurs peuvent lire.</summary>
    public string Copies => Path.Combine(Data, "Copies");

    /// <summary>Les copies supprimées depuis peu, rangées de la même façon. Réservé aux administrateurs.</summary>
    public string DeletedCopies => Path.Combine(Data, "Corbeille");

    /// <summary>Extensions de LibreOffice (.oxt) fournies par l'administrateur.</summary>
    public string Extensions => Path.Combine(Data, "Aides");

    /// <summary>Un profil LibreOffice prêt par mode. Le compte de contrôle les lit sans pouvoir les changer.</summary>
    public string Profiles => Path.Combine(Data, "Modeles");

    public string Software => Path.Combine(Data, "logiciels.json");

    /// <summary>La feuille vierge posée sur le Bureau. L'administrateur peut la remplacer par la sienne.</summary>
    public string BlankSheet => Path.Combine(Data, "Feuille vierge.odt");

    /// <summary>Ce que seul le service lit et écrit.</summary>
    public string Internal => Path.Combine(Data, "Service");

    public string Journal => Path.Combine(Internal, "windows.json");

    /// <summary>Les endroits du PC fermés au compte de contrôle, jusqu'au bout.</summary>
    public string Closed => Path.Combine(Internal, "fermes.json");

    /// <summary>La dernière séance de chaque élève.</summary>
    public string Sessions => Path.Combine(Internal, "Seances");

    public string Network => Path.Combine(Internal, "reseau.json");

    public string Installation => Path.Combine(Internal, "installation.json");

    /// <summary>Lisible par tous : les écrans du contrôle en ont besoin. Seul le service y écrit.</summary>
    public string Preferences(string studentId) => Path.Combine(PreferencesFolder, studentId + ".json");

    public string PreferencesFolder => Path.Combine(Data, "Preferences");

    public string Report => Path.Combine(Data, "verification.json");

    /// <summary>La prochaine version, vérifiée. Seul un administrateur peut toucher à ce fichier, qui va être lancé.</summary>
    public string UpdateInstaller => Path.Combine(Internal, "Preau-Installation.exe");

    public string Update => Path.Combine(Data, "mise-a-jour.json");

    public string Log => Path.Combine(Internal, "journal.txt");
}
