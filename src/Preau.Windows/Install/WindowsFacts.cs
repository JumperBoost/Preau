using System.Globalization;
using Microsoft.Win32;
using Preau.Core;
using Preau.Core.Sessions;
using Preau.Core.Settings;
using Preau.Core.Storage;
using Preau.Windows.Accounts;

namespace Preau.Windows.Install;

/// <summary>« Contrôle intelligent des applications » : allumé, Windows refuse les programmes sans signature payante.</summary>
public enum SmartAppControl
{
    Off,
    On,

    /// <summary>Windows décide encore s'il va l'allumer.</summary>
    Evaluating,
}

/// <summary>Le compte réservé aux contrôles.</summary>
public enum ExamAccountState
{
    None,
    Ready,

    /// <summary>Un compte porte ce nom, et ce n'est pas Préau qui l'a créé.</summary>
    NameTaken,
}

/// <summary>Ce que l'installation regarde sur ce PC avant de commencer.</summary>
public sealed record WindowsFacts(string Edition, string Version, int Build, long FreeSpace, SmartAppControl SmartAppControl)
{
    /// <summary>25H2. Avant, Windows n'est plus corrigé ou n'a pas été essayé.</summary>
    public const int MinimumBuild = 26200;

    public bool IsSupported => Build >= MinimumBuild;

    public ExamAccountState Account { get; init; }

    public static WindowsFacts Read(PreauPaths paths)
    {
        using RegistryKey? windows = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion");
        using RegistryKey? integrity = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\CI\Policy");
        string edition = windows?.GetValue("EditionID") as string ?? "";
        return new WindowsFacts(
            edition switch
            {
                "Core" or "CoreCountrySpecific" or "CoreSingleLanguage" => "Famille",
                "Professional" or "ProfessionalWorkstation" => "Professionnel",
                "ProfessionalEducation" or "Education" => "Éducation",
                "Enterprise" or "EnterpriseS" => "Entreprise",
                _ => edition,
            },
            windows?.GetValue("DisplayVersion") as string ?? "",
            int.TryParse(windows?.GetValue("CurrentBuildNumber") as string, CultureInfo.InvariantCulture, out int build) ? build : 0,
            new DriveInfo(Path.GetPathRoot(Environment.SystemDirectory)!).AvailableFreeSpace,
            integrity?.GetValue("VerifiedAndReputablePolicyState") switch
            {
                1 => SmartAppControl.On,
                2 => SmartAppControl.Evaluating,
                _ => SmartAppControl.Off,
            })
        {
            Account = FindAccount(new JsonStore<Installation>(paths.Installation, PreauJsonContext.Default.Installation).Read()),
        };
    }

    private static ExamAccountState FindAccount(Installation? installation) =>
        installation is not null && !ExamAccount.IsGone(installation) ? ExamAccountState.Ready
        : ExamAccount.Exists(installation?.AccountName ?? new PreauSettings().AccountName) ? ExamAccountState.NameTaken
        : ExamAccountState.None;
}
