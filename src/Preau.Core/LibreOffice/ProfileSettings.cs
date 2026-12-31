using System.Text;
using System.Xml;
using System.Xml.Linq;

namespace Preau.Core.LibreOffice;

public sealed record ProfileOptions
{
    public required bool SpellChecker { get; init; }

    /// <summary>Langues à désactiver, trouvées par <see cref="InstalledDictionaries"/>.</summary>
    public IReadOnlyList<string> SpellingLocales { get; init; } = [];

    /// <summary>Dossier proposé à l'ouverture et à l'enregistrement.</summary>
    public required string WorkFolder { get; init; }
}

/// <summary>Prépare les réglages de LibreOffice pour un mode (fichier registrymodifications.xcu).</summary>
public static class ProfileSettings
{
    public const string FileName = "registrymodifications.xcu";

    private const string Oor = "http://openoffice.org/2001/registry";
    private const string SpellService = "org.openoffice.lingu.MySpellSpellChecker";

    private static readonly XNamespace OorNamespace = Oor;

    public static string Build(ProfileOptions options)
    {
        StringBuilder text = new();
        using (XmlWriter xml = XmlWriter.Create(text, new XmlWriterSettings { OmitXmlDeclaration = true }))
        {
            xml.WriteStartElement("oor", "items", Oor);
            xml.WriteAttributeString("xmlns", "xs", null, "http://www.w3.org/2001/XMLSchema");
            xml.WriteAttributeString("xmlns", "xsi", null, "http://www.w3.org/2001/XMLSchema-instance");
            WriteCommon(xml, options);
            WriteSpelling(xml, options);
            xml.WriteEndElement();
        }

        return """<?xml version="1.0" encoding="UTF-8"?>""" + "\n" + text + "\n";
    }

    /// <summary>
    /// Retire des boutons d'extensions. À écrire après l'installation des extensions : avant, LibreOffice
    /// ne connaît pas ces boutons et efface le réglage.
    /// </summary>
    public static string HideButtons(string settings, IReadOnlyList<string> buttons)
    {
        XDocument document = XDocument.Parse(settings);
        foreach (string button in buttons)
        {
            // Un bouton ne s'affiche que dans son type de document : celui-ci n'existe pas.
            document.Root!.Add(new XElement(
                "item",
                new XAttribute(OorNamespace + "path", button),
                new XElement(
                    "prop",
                    new XAttribute(OorNamespace + "name", "Context"),
                    new XAttribute(OorNamespace + "op", "fuse"),
                    new XElement("value", "aucun"))));
        }

        return """<?xml version="1.0" encoding="UTF-8"?>""" + "\n" + document.Root + "\n";
    }

    /// <summary>
    /// Langues dont le correcteur est actif, d'après le fichier que LibreOffice a réécrit en se fermant.
    /// En mode sans correcteur, la liste doit être vide.
    /// </summary>
    public static IReadOnlyList<string> FindActiveSpellingLocales(string settings) =>
    [
        .. XDocument.Parse(settings).Root!.Elements("item")
            .Where(i => ((string?)i.Attribute(OorNamespace + "path"))?.EndsWith("/ServiceManager/SpellCheckerList", StringComparison.Ordinal) == true)
            .Elements("prop")
            .Where(p => !string.IsNullOrWhiteSpace(p.Value))
            .Select(p => (string)p.Attribute(OorNamespace + "name")!),
    ];

    /// <summary>Adresse file:/// comprise par LibreOffice, sous Windows comme sous Linux.</summary>
    public static string ToFileUrl(string path)
    {
        string[] parts = path.Replace('\\', '/').Trim('/').Split('/');
        return "file:///" + string.Join('/', parts.Select((p, i) => i == 0 && p.EndsWith(':') ? p : Uri.EscapeDataString(p)));
    }

    private static void WriteCommon(XmlWriter xml, ProfileOptions options)
    {
        // Le document lui-même est enregistré chaque minute, pas seulement une copie de secours.
        const string autoSave = "/org.openoffice.Office.Recovery/AutoSave";
        Write(xml, autoSave, "Enabled", "true");
        Write(xml, autoSave, "TimeIntervall", "1");
        Write(xml, autoSave, "UserAutoSaveEnabled", "true");

        const string misc = "/org.openoffice.Office.Common/Misc";
        Write(xml, misc, "FirstRun", "false");
        Write(xml, misc, "ShowTipOfTheDay", "false");
        Write(xml, misc, "CrashReport", "false");
        Write(xml, misc, "CollectUsageInformation", "false");

        // Ni bienvenue, ni nouveautés de la version : ces fenêtres s'ouvraient par-dessus la copie.
        Write(xml, "/org.openoffice.Setup/Product", "WhatsNew", "false");

        // Les macros des documents sont refusées. Celles des extensions installées marchent toujours.
        Write(xml, "/org.openoffice.Office.Common/Security/Scripting", "MacroSecurityLevel", "3");

        Write(
            xml,
            "/org.openoffice.Office.Paths/Paths/org.openoffice.Office.Paths:NamedPath['Work']",
            "WritePath",
            ToFileUrl(options.WorkFolder));
    }

    private static void WriteSpelling(XmlWriter xml, ProfileOptions options)
    {
        const string linguistic = "/org.openoffice.Office.Linguistic";
        string value = options.SpellChecker ? "true" : "false";
        Write(xml, linguistic + "/SpellChecking", "IsSpellAuto", value);
        Write(xml, linguistic + "/GrammarChecking", "IsAutoCheck", value);
        Write(xml, linguistic + "/GrammarChecking", "IsInteractiveCheck", value);
        if (options.SpellChecker)
        {
            return;
        }

        // Compléter un mot ou corriger une majuscule, c'est déjà aider pour l'orthographe.
        Write(xml, "/org.openoffice.Office.Writer/AutoFunction/Completion", "Enable", "false");
        Write(xml, "/org.openoffice.Office.Writer/AutoFunction/Format/ByInput", "Enable", "false");
        foreach (string name in new[] { "UseReplacementTable", "TwoCapitalsAtStart", "CapitalAtStartSentence", "CorrectAccidentalCapsLock" })
        {
            Write(xml, "/org.openoffice.Office.Common/AutoCorrect", name, "false");
        }

        // Le correcteur est retiré, pas seulement masqué : F7 ne propose plus rien.
        // LastFoundSpellCheckers évite que LibreOffice le remette au démarrage.
        foreach (string language in options.SpellingLocales)
        {
            WriteList(xml, linguistic + "/ServiceManager/LastFoundSpellCheckers", language, SpellService);
            WriteList(xml, linguistic + "/ServiceManager/SpellCheckerList", language);
        }
    }

    private static void Write(XmlWriter xml, string path, string name, string value)
    {
        StartProperty(xml, path, name);
        xml.WriteElementString("value", value);
        EndProperty(xml);
    }

    private static void WriteList(XmlWriter xml, string path, string name, params string[] values)
    {
        StartProperty(xml, path, name);
        xml.WriteAttributeString("type", Oor, "oor:string-list");
        xml.WriteStartElement("value");
        foreach (string value in values)
        {
            xml.WriteElementString("it", value);
        }

        xml.WriteEndElement();
        EndProperty(xml);
    }

    private static void StartProperty(XmlWriter xml, string path, string name)
    {
        xml.WriteStartElement("item");
        xml.WriteAttributeString("path", Oor, path);
        xml.WriteStartElement("prop");
        xml.WriteAttributeString("name", Oor, name);
        xml.WriteAttributeString("op", Oor, "fuse");
    }

    private static void EndProperty(XmlWriter xml)
    {
        xml.WriteEndElement();
        xml.WriteEndElement();
    }
}
