using System.Security.Cryptography;
using System.Text;
using System.Xml.Linq;
using Preau.Core.Aids;

namespace Preau.Core.Locking;

/// <summary>Une règle, écrite comme Windows l'attend dans le registre.</summary>
public sealed record FilterRule(string Id, string Xml);

/// <summary>
/// Les règles AppLocker d'un mode. Elles ne visent que le compte de contrôle : pour les autres,
/// une règle « tout est permis » laisse Windows comme avant.
/// </summary>
public sealed record FilterPolicy(IReadOnlyList<FilterRule> Programs, IReadOnlyList<FilterRule> StoreApps)
{
    /// <summary>Logiciels permis, écrits comme dans AppLocker.</summary>
    public IReadOnlyList<string> AllowedPaths { get; private init; } = [];

    public IReadOnlyList<string> AllowedPackages { get; private init; } = [];

    public IReadOnlyList<string> BlockedPaths { get; private init; } = [];

    public IReadOnlyList<string> BlockedPackages { get; private init; } = [];

    /// <summary>Absents du filtre : programmes de Windows dont <see cref="ProgramRules"/> accepte la fenêtre.</summary>
    public IReadOnlyList<string> WindowsScreens { get; private init; } = [];

    /// <summary>Absents du filtre : seulement laissés ouverts par <see cref="ProgramRules"/>.</summary>
    public IReadOnlyList<string> PathsOpenedByWindows { get; private init; } = [];

    /// <summary>Absents du filtre : fermés par <see cref="ProgramRules"/>.</summary>
    public IReadOnlyList<string> PathsClosedByPreau { get; private init; } = [];

    private const string Everyone = "S-1-1-0";
    private const string MicrosoftPublisher = "CN=MICROSOFT CORPORATION, O=MICROSOFT CORPORATION, L=REDMOND, S=WASHINGTON, C=US";
    private const string WindowsRoot = "%WINDIR%\\";

    public static FilterPolicy Build(string accountSid, SoftwareList software, AidCatalog catalog, IEnumerable<string> allowedAids)
    {
        HashSet<string> allowed = [.. allowedAids];
        Aid[] programs = [.. catalog.All.Where(a => a.Kind == AidKind.Program)];
        bool hasAddedSoftware = catalog.Added.Any(a => a.Kind == AidKind.Program && allowed.Contains(a.Id));
        string[] allowedPaths =
        [
            .. software.Allowed.SelectMany(a => a.Paths)
                .Concat(programs.Where(a => allowed.Contains(a.Id)).SelectMany(a => a.Paths))
                .Concat(hasAddedSoftware ? software.UsedByAddedSoftware : [])
                .Select(ToRulePath)
                .Distinct(StringComparer.OrdinalIgnoreCase),
        ];

        // Tout ce qui est dans Windows est permis, sauf les outils nommés. Bloquer Windows fichier par fichier
        // empêcherait la session de s'ouvrir après une mise à jour.
        XElement[] exceptions =
        [
            PathCondition(WindowsRoot + "*"),
            .. allowedPaths.Where(p => !IsInWindows(p)).Select(PathCondition),
        ];

        // Une aide de Windows coupée dans ce mode devient un outil interdit, sauf si une aide permise en a besoin.
        IEnumerable<string> refusedAids = programs.Where(a => !allowed.Contains(a.Id)).SelectMany(a => a.Paths).Select(ToRulePath)
            .Where(IsInWindows);
        string[] blocked =
        [
            .. software.BlockedPaths.Concat(refusedAids)
                .Where(p => !allowedPaths.Contains(p, StringComparer.OrdinalIgnoreCase))
                .Distinct(StringComparer.OrdinalIgnoreCase),
        ];

        List<FilterRule> programRules =
        [
            PathRule("Préau : les autres comptes ne changent pas", Everyone, "Allow", "*"),
            PathRule("Préau : seulement les logiciels du contrôle", accountSid, "Deny", "*", exceptions),
            .. blocked.Select(p => PathRule($"Préau : {p}", accountSid, "Deny", p)),
        ];

        string[] packages =
            [.. programs.Where(a => allowed.Contains(a.Id)).SelectMany(a => a.Packages).Distinct(StringComparer.OrdinalIgnoreCase)];
        XElement[] storeExceptions =
        [
            .. software.AllowedPublishers.Select(p => PublisherCondition(p, "*")),
            .. packages.Select(p => PublisherCondition(MicrosoftPublisher, p.ToUpperInvariant())),
        ];
        List<FilterRule> storeRules =
        [
            Rule("FilePublisherRule", "Préau : les autres comptes ne changent pas", Everyone, "Allow", PublisherCondition("*", "*"), []),
            Rule("FilePublisherRule", "Préau : seulement les applications de Windows", accountSid, "Deny", PublisherCondition("*", "*"), storeExceptions),
            .. software.BlockedPackages.Select(p =>
                Rule("FilePublisherRule", $"Préau : {p}", accountSid, "Deny", PublisherCondition("*", p.ToUpperInvariant()), [])),
        ];

        return new FilterPolicy(programRules, storeRules)
        {
            AllowedPaths = allowedPaths,
            AllowedPackages = packages,
            BlockedPaths = blocked,
            BlockedPackages = software.BlockedPackages,
            WindowsScreens = [.. software.WindowsScreens.Select(ToRulePath)],
            PathsOpenedByWindows = [.. software.OpenedByWindows.Select(ToRulePath)],
            PathsClosedByPreau = [.. software.ClosedByPreau.Select(ToRulePath)],
        };
    }

    /// <summary>« %ProgramFiles(x86)%/X/y.exe » devient « %PROGRAMFILES%\X\y.exe » : AppLocker n'a qu'un nom pour les deux dossiers.</summary>
    public static string ToRulePath(string path)
    {
        string rule = path.Replace('/', '\\');
        foreach ((string from, string to) in Replacements)
        {
            if (rule.StartsWith(from, StringComparison.OrdinalIgnoreCase))
            {
                return to + rule[from.Length..];
            }
        }

        return rule;
    }

    private static readonly (string From, string To)[] Replacements =
    [
        ("%ProgramFiles(x86)%\\", "%PROGRAMFILES%\\"),
        ("%ProgramFiles%\\", "%PROGRAMFILES%\\"),
        ("%windir%\\System32\\", "%SYSTEM32%\\"),
        ("%windir%\\", WindowsRoot),
    ];

    private static bool IsInWindows(string rulePath) =>
        rulePath.StartsWith(WindowsRoot, StringComparison.OrdinalIgnoreCase)
        || rulePath.StartsWith("%SYSTEM32%\\", StringComparison.OrdinalIgnoreCase);

    private static FilterRule PathRule(string name, string who, string action, string path, params XElement[] exceptions) =>
        Rule("FilePathRule", name, who, action, PathCondition(path), exceptions);

    private static FilterRule Rule(string kind, string name, string who, string action, XElement condition, XElement[] exceptions)
    {
        // L'identifiant dépend du contenu : appliquer deux fois le même filtre ne change rien.
        string content = $"{kind}|{name}|{who}|{action}|{condition}|{string.Concat(exceptions.Select(e => e.ToString()))}";
        string id = new Guid(SHA256.HashData(Encoding.UTF8.GetBytes(content)).AsSpan(0, 16)).ToString();
        XElement rule = new(
            kind,
            new XAttribute("Id", id),
            new XAttribute("Name", name),
            new XAttribute("Description", ""),
            new XAttribute("UserOrGroupSid", who),
            new XAttribute("Action", action),
            new XElement("Conditions", condition),
            exceptions.Length > 0 ? new XElement("Exceptions", exceptions) : null);
        return new FilterRule(id, rule.ToString(SaveOptions.DisableFormatting));
    }

    private static XElement PathCondition(string path) => new("FilePathCondition", new XAttribute("Path", path));

    private static XElement PublisherCondition(string publisher, string product) => new(
        "FilePublisherCondition",
        new XAttribute("PublisherName", publisher),
        new XAttribute("ProductName", product),
        new XAttribute("BinaryName", "*"),
        new XElement("BinaryVersionRange", new XAttribute("LowSection", "*"), new XAttribute("HighSection", "*")));
}
