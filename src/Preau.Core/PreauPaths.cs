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

    public string Settings => Path.Combine(Data, "reglages.json");

    public string Copies => Path.Combine(Data, "Copies");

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

    public string Session => Path.Combine(Internal, "seance.json");

    public string Network => Path.Combine(Internal, "reseau.json");

    public string Installation => Path.Combine(Internal, "installation.json");

    public string Report => Path.Combine(Data, "verification.json");

    /// <summary>La prochaine version, vérifiée. Seul un administrateur peut toucher à ce fichier, qui va être lancé.</summary>
    public string UpdateInstaller => Path.Combine(Internal, "Preau-Installation.exe");

    public string Update => Path.Combine(Data, "mise-a-jour.json");

    public string Log => Path.Combine(Internal, "journal.txt");
}
