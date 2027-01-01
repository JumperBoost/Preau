using System.Runtime.InteropServices;
using System.Security.AccessControl;
using System.Security.Principal;
using Microsoft.Win32;
using Microsoft.Win32.SafeHandles;
using Preau.Core;

namespace Preau.Windows.Accounts;

/// <summary>
/// Règle le bureau du compte de contrôle. Tout est écrit dans le registre du compte lui-même :
/// ces réglages disparaissent avec lui, sans rien changer aux autres comptes.
/// </summary>
public static unsafe partial class ExamProfile
{
    private const string TemporaryName = "Preau-Reglages";
    private const string Policies = @"Software\Microsoft\Windows\CurrentVersion\Policies";
    private const string Advanced = @"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced";

    private const string Edge = @"Software\Policies\Microsoft\Edge";

    // Ce que l'Explorateur met dans « Nouveau ». Il refait cette liste lui-même, sauf s'il ne peut pas l'écrire.
    private const string NewMenu = @"Software\Microsoft\Windows\CurrentVersion\Explorer\Discardable\PostSetup\ShellNew";

    /// <summary>Les seules pages des Paramètres de Windows utiles pendant un contrôle : écran, son, souris, pavé tactile, taille du texte.</summary>
    private const string UsefulPages = "showonly:display;nightlight;sound;mousetouchpad;devices-touchpad;easeofaccess-display";

    private static readonly string[] NewMenuTypes = ["Folder", ".odt", ".ods", ".odp"];

    private static readonly (string Key, string Name, object Value)[] Settings =
    [
        ($@"{Policies}\Explorer", "SettingsPageVisibility", UsefulPages),
        ($@"{Policies}\Explorer", "RestrictCpl", 1), // Seulement les éléments d'une liste absente : le panneau de configuration est vide.

        // Explorateur : le disque du PC est caché, la clé USB et le Bureau restent visibles.
        ($@"{Policies}\Explorer", "NoDrives", 4),
        ($@"{Policies}\Explorer", "NoRun", 1),
        ($@"{Policies}\System", "DisableRegistryTools", 1),
        ($@"{Policies}\System", "DisableTaskMgr", 1),
        ($@"{Policies}\System", "DisableChangePassword", 1),
        ($@"{Advanced}", "HideFileExt", 0),
        ($@"{Advanced}", "TaskbarMn", 0),
        ($@"{Advanced}", "ShowTaskViewButton", 0),
        ($@"{Advanced}", "ShowCopilotButton", 0),
        ($@"{Advanced}", "LaunchTo", 1),
        ($@"{Advanced}", "StartShownOnUpgrade", 1), // Sinon le menu Démarrer s'ouvre seul la première fois.
        (@"Software\Microsoft\Windows\CurrentVersion\Search", "SearchboxTaskbarMode", 0),
        (@"Software\Policies\Microsoft\Windows\Explorer", "DisableSearchBoxSuggestions", 1),

        // Barre des tâches : ni Store, ni Edge, que le mode peut refuser. Les logiciels permis sont sur le Bureau.
        (@"Software\Policies\Microsoft\Windows\Explorer", "NoPinningStoreToTaskbar", 1),
        (@"Software\Policies\Microsoft\Windows\Explorer", "StartLayoutFile", PreauPaths.Default.Taskbar),
        (@"Software\Policies\Microsoft\Windows\Explorer", "LockedStartLayout", 1),

        // « En savoir plus sur cette image » ouvre une page d'Internet.
        (@"Software\Microsoft\Windows\CurrentVersion\Explorer\HideDesktopIcons\NewStartPanel", "{2cc5ca98-6485-489a-920e-b3e88a6ccce3}", 1),

        // Le contrôle d'avant ne laisse pas ses fichiers dans le menu Démarrer.
        ($@"{Advanced}", "Start_TrackDocs", 0),
        ($@"{Policies}\Explorer", "NoRecentDocsHistory", 1),

        // Rien ne démarre avec la session, ni OneDrive ni les outils du fabricant : Windows afficherait un refus pour chacun.
        ($@"{Policies}\Explorer", "DisableCurrentUserRun", 1),
        ($@"{Policies}\Explorer", "DisableCurrentUserRunOnce", 1),
        ($@"{Policies}\Explorer", "DisableLocalMachineRun", 1),
        ($@"{Policies}\Explorer", "DisableLocalMachineRunOnce", 1),

        // Edge ne sert qu'à voir un PDF ou une image : ni jeu, ni Copilot, ni correcteur, ni page du contrôle d'avant.
        (Edge, "HideFirstRunExperience", 1),
        (Edge, "BrowserSignin", 0),
        (Edge, "AllowSurfGame", 0),
        (Edge, "HubsSidebarEnabled", 0),
        (Edge, "Microsoft365CopilotChatIconEnabled", 0),
        (Edge, "ComposeInlineEnabled", 0),
        (Edge, "GenAILocalFoundationalModelSettings", 1),
        (Edge, "BuiltInAIAPIsEnabled", 0),
        (Edge, "SpellcheckEnabled", 0),
        (Edge, "MicrosoftEditorProofingEnabled", 0),
        (Edge, "TextPredictionEnabled", 0),
        (Edge, "StartupBoostEnabled", 0),
        (Edge, "BackgroundModeEnabled", 0),
        (Edge, "HideRestoreDialogEnabled", 1),
        (Edge, "SavingBrowserHistoryDisabled", 1),

        // Aucune aide à l'orthographe venue de Windows : c'est le mode qui décide.
        (@"Software\Microsoft\Input\Settings", "EnableHwkbTextPrediction", 0),
        (@"Software\Microsoft\Input\Settings", "EnableHwkbAutocorrection", 0),
        (@"Software\Microsoft\Input\Settings", "MultilingualEnabled", 0),
        (@"Software\Microsoft\TabletTip\1.7", "EnableAutocorrection", 0),
        (@"Software\Microsoft\TabletTip\1.7", "EnableSpellchecking", 0),
        (@"Software\Microsoft\TabletTip\1.7", "EnableTextPrediction", 0),

        // Ni accueil, ni publicité, ni notification pendant un contrôle.
        (@"Software\Microsoft\Windows\CurrentVersion\UserProfileEngagement", "ScoobeSystemSettingEnabled", 0),
        (@"Software\Microsoft\Windows\CurrentVersion\ContentDeliveryManager", "SubscribedContent-310093Enabled", 0),
        (@"Software\Microsoft\Windows\CurrentVersion\ContentDeliveryManager", "SilentInstalledAppsEnabled", 0),
        (@"Software\Microsoft\Windows\CurrentVersion\PushNotifications", "ToastEnabled", 0),
        (@"Software\Microsoft\GameBar", "ShowStartupPanel", 0),
        (@"System\GameConfigStore", "GameDVR_Enabled", 0),

        // Windows prend un écran entier pour un jeu et ouvre la Xbox Game Bar. Le filtre la refuse, avec une fenêtre inquiétante.
        (@"Software\Microsoft\GameBar", "UseNexusForGameBarEnabled", 0),
        (@"Software\Microsoft\Windows\CurrentVersion\GameDVR", "AppCaptureEnabled", 0),
    ];

    /// <summary>À appeler avant que la session s'ouvre : Windows lit ces réglages à l'ouverture.</summary>
    /// <returns>Les réglages refusés. Windows en protège certains, et la liste change avec les versions.</returns>
    public static IReadOnlyList<string> Prepare(string sid)
    {
        if (Microsoft.Win32.Registry.Users.OpenSubKey(sid) is { } loaded)
        {
            using (loaded)
            {
                return Write(sid, sid);
            }
        }

        string profile = ExamAccount.FindProfile(sid)
            ?? throw new InvalidOperationException("Le dossier du compte de contrôle n'existe pas encore.");
        EnablePrivileges("SeBackupPrivilege", "SeRestorePrivilege");
        WindowsError.ThrowIfError(
            RegLoadKey(unchecked((nint)0x80000003), TemporaryName, Path.Combine(profile, "NTUSER.DAT")),
            "Ouverture des réglages du compte de contrôle");
        try
        {
            return Write(TemporaryName, sid);
        }
        finally
        {
            WindowsError.ThrowIfError(
                RegUnLoadKey(unchecked((nint)0x80000003), TemporaryName), "Fermeture des réglages du compte de contrôle");
        }
    }

    private static List<string> Write(string hive, string sid)
    {
        List<string> refused = [];
        foreach ((string key, string name, object value) in Settings)
        {
            try
            {
                using RegistryKey opened = Microsoft.Win32.Registry.Users.CreateSubKey($@"{hive}\{key}");
                opened.SetValue(name, value, value is string ? RegistryValueKind.String : RegistryValueKind.DWord);
            }
            catch (UnauthorizedAccessException)
            {
                refused.Add(name);
            }
        }

        try
        {
            LimitNewMenu(hive, sid);
        }
        catch (Exception e) when (e is UnauthorizedAccessException or IOException)
        {
            refused.Add(nameof(NewMenu));
        }

        return refused;
    }

    /// <summary>« Nouveau » propose un dossier, un texte, un classeur ou une présentation : ni raccourci vers un programme, ni archive.</summary>
    private static void LimitNewMenu(string hive, string sid)
    {
        RegistrySecurity rights = new();
        rights.AddAccessRule(new RegistryAccessRule(new SecurityIdentifier(WellKnownSidType.LocalSystemSid, null), RegistryRights.FullControl, AccessControlType.Allow));
        rights.AddAccessRule(new RegistryAccessRule(new SecurityIdentifier(sid), RegistryRights.ReadKey, AccessControlType.Allow));
        Microsoft.Win32.Registry.Users.DeleteSubKeyTree($@"{hive}\{NewMenu}", throwOnMissingSubKey: false);
        using RegistryKey menu = Microsoft.Win32.Registry.Users.CreateSubKey($@"{hive}\{NewMenu}", RegistryKeyPermissionCheck.ReadWriteSubTree, rights);
        menu.SetValue("Classes", NewMenuTypes, RegistryValueKind.MultiString);
    }

    private static void EnablePrivileges(params ReadOnlySpan<string> names)
    {
        WindowsError.ThrowIfFalse(OpenProcessToken(-1, 0x20 | 0x8, out SafeAccessTokenHandle token), "Lecture des droits de Préau");
        using (token)
        {
            foreach (string name in names)
            {
                TokenPrivilege privilege = new() { Count = 1, Attributes = 2 };
                WindowsError.ThrowIfFalse(LookupPrivilegeValue(null, name, out privilege.Id), $"Droit {name}");
                WindowsError.ThrowIfFalse(AdjustTokenPrivileges(token, false, &privilege, 0, 0, 0), $"Droit {name}");
            }
        }
    }

    [StructLayout(LayoutKind.Sequential, Pack = 4)]
    private struct TokenPrivilege
    {
        public uint Count;
        public long Id;
        public uint Attributes;
    }

    [LibraryImport("advapi32.dll", EntryPoint = "RegLoadKeyW", StringMarshalling = StringMarshalling.Utf16)]
    private static partial uint RegLoadKey(nint root, string name, string file);

    [LibraryImport("advapi32.dll", EntryPoint = "RegUnLoadKeyW", StringMarshalling = StringMarshalling.Utf16)]
    private static partial uint RegUnLoadKey(nint root, string name);

    [LibraryImport("advapi32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool OpenProcessToken(nint process, uint access, out SafeAccessTokenHandle token);

    [LibraryImport("advapi32.dll", EntryPoint = "LookupPrivilegeValueW", SetLastError = true, StringMarshalling = StringMarshalling.Utf16)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool LookupPrivilegeValue(string? system, string name, out long id);

    [LibraryImport("advapi32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool AdjustTokenPrivileges(
        SafeAccessTokenHandle token, [MarshalAs(UnmanagedType.Bool)] bool disableAll, TokenPrivilege* state, uint size, nint previous, nint needed);
}
