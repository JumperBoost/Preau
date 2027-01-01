using System.IO.Enumeration;

namespace Preau.Core.Locking;

/// <summary>
/// Dit si un programme déjà ouvert a le droit d'y être. Sert de filet si Windows laisse passer
/// un logiciel que le filtre devait bloquer.
/// </summary>
public sealed class ProgramRules
{
    // Applications signées par Windows, rangées avec celles du Store : widgets, saisie, menu Démarrer.
    private const string WindowsPackageMark = "_cw5n1h2txyewy";

    private readonly string _windows;
    private readonly HashSet<string> _allowed;
    private readonly string[] _allowedPatterns;
    private readonly string[] _allowedPackages;
    private readonly string[] _blocked;
    private readonly string[] _blockedPackages;
    private readonly string[] _windowsScreens;

    public ProgramRules(FilterPolicy policy, string windows, IEnumerable<string> programFiles)
    {
        _windows = windows.TrimEnd('\\') + "\\";
        string[] roots = [.. programFiles.Select(p => p.TrimEnd('\\') + "\\").Distinct(StringComparer.OrdinalIgnoreCase)];
        _allowed = new HashSet<string>(policy.AllowedPaths.Concat(policy.PathsOpenedByWindows).SelectMany(p => Expand(p, roots)), StringComparer.OrdinalIgnoreCase);
        _allowedPatterns = [.. _allowed.Select(ToPattern)];
        _blocked = [.. policy.BlockedPaths.Concat(policy.PathsClosedByPreau).SelectMany(p => Expand(p, roots)).Select(ToPattern)];
        _blockedPackages = [.. policy.BlockedPackages.Select(p => $"\\{p}_")];
        _windowsScreens = [.. policy.WindowsScreens.SelectMany(p => Expand(p, roots)).Select(ToPattern)];
        _allowedPackages = [.. policy.AllowedPackages.Select(p => $@"\WindowsApps\{p}_")];
    }

    public bool IsAllowed(string program)
    {
        if (_allowed.Contains(program))
        {
            return true;
        }

        if (_blocked.Any(b => Matches(program, b)) || _blockedPackages.Any(p => program.Contains(p, StringComparison.OrdinalIgnoreCase)))
        {
            return false;
        }

        return _allowedPatterns.Any(a => Matches(program, a))
            || program.StartsWith(_windows, StringComparison.OrdinalIgnoreCase)
            || program.Contains(WindowsPackageMark, StringComparison.OrdinalIgnoreCase)
            || _allowedPackages.Any(p => program.Contains(p, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>
    /// Une pièce d'un logiciel permis, comme celles qu'Edge lance à sa première ouverture. Le filtre la refuse déjà :
    /// l'élève n'y est pour rien, et n'a pas à être prévenu.
    /// </summary>
    public bool IsPartOfAllowed(string program) =>
        !program.StartsWith(_windows, StringComparison.OrdinalIgnoreCase)
        && _allowedPatterns.Any(a => Matches(program, a[..(a.LastIndexOf('\\') + 1)] + "*"));

    /// <summary>
    /// Plus sévère pour un programme qui montre une fenêtre : ceux de Windows doivent être connus, comme « Paramètres ».
    /// Les autres sont des outils que l'élève a ouverts, et que la liste des interdits ne connaît pas encore.
    /// </summary>
    public bool CanShowWindow(string program) =>
        IsAllowed(program)
        && (_windowsScreens.Length == 0
            || !program.StartsWith(_windows, StringComparison.OrdinalIgnoreCase)
            || _allowed.Contains(program)
            || _windowsScreens.Any(s => Matches(program, s)));

    private IEnumerable<string> Expand(string rulePath, string[] programFiles)
    {
        const string program = "%PROGRAMFILES%\\";
        const string system = "%SYSTEM32%\\";
        const string windows = "%WINDIR%\\";
        if (rulePath.StartsWith(program, StringComparison.OrdinalIgnoreCase))
        {
            return programFiles.Select(r => r + rulePath[program.Length..]);
        }

        if (rulePath.StartsWith(system, StringComparison.OrdinalIgnoreCase))
        {
            string rest = rulePath[system.Length..];
            return [_windows + "System32\\" + rest, _windows + "SysWOW64\\" + rest];
        }

        return rulePath.StartsWith(windows, StringComparison.OrdinalIgnoreCase) ? [_windows + rulePath[windows.Length..]] : [rulePath];
    }

    private static bool Matches(string program, string pattern) => FileSystemName.MatchesSimpleExpression(pattern, program);

    /// <summary>L'étoile vaut n'importe quoi, comme dans AppLocker. La barre, elle, doit être doublée.</summary>
    private static string ToPattern(string path) => path.Replace(@"\", @"\\", StringComparison.Ordinal);
}
