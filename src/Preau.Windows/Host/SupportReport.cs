using System.Globalization;
using System.Text;
using Microsoft.Win32;
using Preau.Core;
using Preau.Core.Checks;
using Preau.Core.LibreOffice;
using Preau.Core.Link;
using Preau.Core.Sessions;
using Preau.Core.Settings;
using Preau.Core.Storage;
using Preau.Windows.Accounts;
using Preau.Windows.Install;
using Preau.Windows.Services;

namespace Preau.Windows.Host;

/// <summary>Tout ce qu'il faut pour comprendre une panne sans avoir le PC, et rien sur la personne. À lire avec les droits d'administrateur.</summary>
public static class SupportReport
{
    private const int LogLines = 400;
    private const string UserList = @"SOFTWARE\Microsoft\Windows NT\CurrentVersion\ProfileList";

    // Les services de Windows dont dépend un contrôle.
    private static readonly string[] Services = [PreauHost.ServiceName, "AppIDSvc", "BFE", "MpsSvc", "NlaSvc"];

    public static string Write(PreauPaths paths, Reply status, PreauSettings settings)
    {
        StringBuilder text = new();
        Add("Rapport de Préau", () =>
        [
            $"Préau {HealthChecker.PreauVersion}",
            $"Windows {HealthChecker.ReadWindowsVersion()}, {System.Runtime.InteropServices.RuntimeInformation.OSArchitecture}",
            $"Écrit le {DateTimeOffset.Now.ToString("yyyy-MM-dd HH:mm zzz", CultureInfo.InvariantCulture)}",
            $"PC allumé depuis {TimeSpan.FromMilliseconds(Environment.TickCount64).TotalHours.ToString("0.0", CultureInfo.InvariantCulture)} h",
        ]);
        Add("Service", () =>
        [
            status.Ok ? $"Il répond. Phase : {status.Exam?.Phase}, Internet coupé : {status.Exam?.InternetCut}" : $"Il ne répond pas : {status.Message}",
            .. Services.Select(s => $"{s} : {(!WindowsServices.Exists(s) ? "absent" : WindowsServices.IsRunning(s) ? "en marche" : "arrêté")}"),
            .. status.Installing.Select(i => $"Installation de {i.Id} : {i.Step} {i.Problem}"),
            status.Update is { } update ? $"Mise à jour : cherchée le {update.Checked:yyyy-MM-dd HH:mm}, prête : {update.Ready ?? "non"}, essayée : {update.Tried}, problème : {update.Problem ?? "aucun"}" : "Mise à jour : jamais cherchée",
        ]);
        Add("Dernière vérification", () => [status.Report?.ToText().TrimEnd() ?? "Aucune"]);
        Add("Ce PC", () =>
        {
            WindowsFacts facts = WindowsFacts.Read(paths);
            return [$"Compte Examen : {facts.Account}, refait le : {status.AccountRecreated?.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture) ?? "jamais"}", $"Contrôle intelligent des applications : {facts.SmartAppControl}", $"Place libre : {facts.FreeSpace >> 20} Mo"];
        });
        Add("LibreOffice", () =>
        [
            OfficeInstallation.Find() is { } office ? $"{System.Diagnostics.FileVersionInfo.GetVersionInfo(office.Soffice).FileVersion}, {office.ProgramFolder}" : "Absent",
            .. ListFiles(paths.Extensions, "*.oxt"),
            .. Directory.Exists(paths.Profiles) ? Directory.GetDirectories(paths.Profiles).Select(d => $"Profil {Path.GetFileName(d)}, {Directory.GetLastWriteTime(d):yyyy-MM-dd HH:mm}") : [],
        ]);
        Add("Réglages", () =>
        [
            .. settings.Modes.Select(m => $"Mode {m.Name} ({m.Id}) : {(m.Aids.Count == 0 ? "aucune aide" : string.Join(", ", m.Aids))}"),
            .. settings.CustomAids.Select(a => $"Aide ajoutée {a.Id}, {a.Kind} : {string.Join(", ", a.Paths)}"),
            $"Élèves : {settings.ActiveStudents.Count}, dont {settings.ActiveStudents.Count(s => s.AccountSid is not null)} avec un compte Windows",
            $"Reprise : {settings.ResumeMinutes} min, compte masqué : {settings.HideAccount}, mises à jour automatiques : {settings.AutomaticUpdates}",
            $"Apparence : {settings.Appearance.Font}, espacé : {settings.Appearance.SpacedText}, thème : {settings.Appearance.Theme}",
            .. settings.Validate(Core.Aids.AidCatalog.LoadBuiltin()).Select(p => $"Problème : {p}"),
        ]);
        Add("Fichiers du programme", () => ListFiles(paths.Program, "*"));
        Add($"Journal du service, {LogLines} dernières lignes", () =>
            [.. new[] { paths.Log + ".ancien", paths.Log }.Where(File.Exists).SelectMany(File.ReadLines).TakeLast(LogLines)]);
        return Privacy.Hide(text.ToString(), [.. settings.Students.Select(s => s.Name), Environment.UserName, Environment.MachineName, .. ListAccounts(settings.AccountName)]);

        void Add(string title, Func<IEnumerable<string>> read)
        {
            text.Append("=== ").AppendLine(title);
            try
            {
                foreach (string line in read())
                {
                    text.AppendLine(line);
                }
            }
            catch (Exception e) when (e is not OutOfMemoryException)
            {
                text.AppendLine(CultureInfo.InvariantCulture, $"Illisible : {e.Message}"); // Une partie en panne ne doit pas cacher les autres.
            }

            text.AppendLine();
        }
    }

    private static IEnumerable<string> ListFiles(string folder, string pattern) => Directory.Exists(folder)
        ? new DirectoryInfo(folder).GetFiles(pattern, SearchOption.AllDirectories)
            .Select(f => $"{Path.GetRelativePath(folder, f.FullName)}, {f.Length} octets, {f.LastWriteTime:yyyy-MM-dd HH:mm}")
        : [$"{folder} n'existe pas"];

    /// <summary>Les noms des personnes qui ont une session sur ce PC.</summary>
    private static IEnumerable<string> ListAccounts(string examAccount)
    {
        using RegistryKey? list = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(UserList);
        foreach (string sid in list?.GetSubKeyNames().Where(s => s.StartsWith("S-1-5-21-", StringComparison.Ordinal)) ?? [])
        {
            if (ExamAccount.FindName(sid) is { } name && name != examAccount)
            {
                yield return name;
            }
        }
    }
}
