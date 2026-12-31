using Microsoft.Win32;
using Preau.Core.Changes;
using Preau.Windows.Registry;

namespace Preau.Windows.Accounts;

/// <summary>
/// Pendant un contrôle, Windows refuse les demandes de mot de passe administrateur au lieu de les afficher :
/// connaître ce mot de passe ne suffit plus à rallumer Internet. Un administrateur garde ses droits dans sa propre session.
/// </summary>
internal sealed class ElevationBlock(ChangeJournal journal)
{
    private const string Key = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\System";
    private const string Name = "ConsentPromptBehaviorUser";
    private const int RefuseQuietly = 0;

    private static readonly SystemChange Change = new() { Kind = ChangeKind.RegistryValue, Target = Key, Name = Name };

    public void Apply()
    {
        using (RegistryKey? key = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(Key))
        {
            if (key?.GetValue(Name) is RefuseQuietly)
            {
                return;
            }
        }

        new RegistryEditor(journal).Set(Key, Name, RefuseQuietly, RegistryValueKind.DWord);
    }

    /// <summary>L'ancienne valeur est notée sur le disque : elle revient aussi après une panne.</summary>
    public void Release()
    {
        if (journal.IsRecorded(Change))
        {
            journal.Revert(new SystemReverter(), Change.ConcernsSameAs);
        }
    }
}
