using System.ComponentModel;
using System.Diagnostics;
using System.Security.Claims;
using System.Security.Principal;
using Preau.Core.Settings;
using Preau.Windows.Host;
using Preau.Windows.Install;

namespace Preau.App;

/// <summary>Les écrans que Préau peut ouvrir.</summary>
internal enum PreauScreen
{
    /// <summary>Le contrôle, dans la session du compte Examen.</summary>
    Exam,

    /// <summary>L'espace de l'élève, dans sa session habituelle.</summary>
    Student,

    Management,
    Setup,
    Removal,

    /// <summary>L'avis en bas à droite, quand quelque chose ne va pas.</summary>
    Notice,
}

/// <summary>
/// Choisit l'écran selon la façon dont Préau est lancé. Fait avant d'ouvrir quoi que ce soit : souvent,
/// il n'y a rien à montrer, parce qu'un autre Préau prend la suite.
/// </summary>
internal static class ScreenChoice
{
    /// <summary>Lancé par le service dans la session de contrôle.</summary>
    public const string ExamArgument = "--controle";

    public const string StudentTitle = "Préau";
    public const string ManagementTitle = "Préau, gestion";
    public const string SetupTitle = "Installer Préau";

    /// <returns>Null s'il n'y a rien à montrer.</returns>
    public static PreauScreen? Make(string? argument, PreauSettings settings) => argument switch
    {
        ExamArgument => PreauScreen.Exam,
        PreauHost.NoticeArgument => PreauScreen.Notice,
        PreauInstaller.SetupArgument => IsElevated(argument) && !RunningWindow.BringForward(SetupTitle) ? PreauScreen.Setup : null,
        PreauInstaller.RemoveArgument => IsElevated(argument) ? PreauScreen.Removal : null,
        PreauInstaller.ManagementArgument => OpenManagement(),

        // Dans la session de contrôle, le service a déjà ouvert les bons écrans.
        null when Environment.UserName.Equals(settings.AccountName, StringComparison.OrdinalIgnoreCase) => null,
        null when IsAdministrator() && settings.FindStudentOf(AccountSid) is null => OpenManagement(),
        null => RunningWindow.BringForward(StudentTitle) || RunningWindow.BringForward(ManagementTitle) ? null : PreauScreen.Student,
        _ => null,
    };

    /// <summary>Le compte Windows de la personne devant l'écran.</summary>
    public static string AccountSid
    {
        get
        {
            using WindowsIdentity user = WindowsIdentity.GetCurrent();
            return user.User!.Value;
        }
    }

    private static PreauScreen? OpenManagement() =>
        IsElevated(PreauInstaller.ManagementArgument) && !RunningWindow.BringForward(ManagementTitle) ? PreauScreen.Management : null;

    /// <summary>
    /// La personne fait-elle partie des administrateurs, même si Préau n'a pas encore ces droits ?
    /// Windows les retire du programme jusqu'à la question « Voulez-vous autoriser cette application ? ».
    /// </summary>
    public static bool IsAdministrator()
    {
        const string administrators = "S-1-5-32-544";
        using WindowsIdentity user = WindowsIdentity.GetCurrent();
        return Environment.IsPrivilegedProcess
            || user.Claims.Any(c => c.Type is ClaimTypes.GroupSid or ClaimTypes.DenyOnlySid && c.Value == administrators);
    }

    /// <summary>Sinon, relance Préau en demandant ces droits à Windows. Répondre « Non » ferme simplement Préau.</summary>
    private static bool IsElevated(string argument)
    {
        if (Environment.IsPrivilegedProcess)
        {
            return true;
        }

        try
        {
            Process.Start(new ProcessStartInfo(Environment.ProcessPath!, argument) { UseShellExecute = true, Verb = "runas" })?.Dispose();
        }
        catch (Win32Exception)
        {
            // L'utilisateur a refusé.
        }

        return false;
    }
}
