using Microsoft.Win32;
using Preau.Core.Changes;
using Preau.Windows.Registry;

namespace Preau.Windows.Accounts;

/// <summary>Montre ou cache le compte de contrôle sur l'écran de connexion.</summary>
internal sealed class AccountVisibility(string accountName, ChangeJournal journal)
{
    private const string Key = @"SOFTWARE\Microsoft\Windows NT\CurrentVersion\Winlogon\SpecialAccounts\UserList";

    /// <summary>Le temps d'aller sur l'écran de connexion et de choisir le compte.</summary>
    private static readonly TimeSpan ShowTime = TimeSpan.FromMinutes(5);

    private long _shownUntil;

    /// <summary>L'élève part vers l'écran de connexion : le compte doit y être.</summary>
    public void ShowForAWhile()
    {
        Volatile.Write(ref _shownUntil, Environment.TickCount64 + (long)ShowTime.TotalMilliseconds);
        Set(isVisible: true);
    }

    /// <param name="isOpen">La session de contrôle est ouverte : l'élève y est, le compte peut se recacher.</param>
    public void Apply(bool isHidden, bool isOpen)
    {
        if (isHidden && !isOpen && Environment.TickCount64 < Volatile.Read(ref _shownUntil))
        {
            return;
        }

        Set(isVisible: !isHidden);
    }

    private void Set(bool isVisible)
    {
        using (RegistryKey? key = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(Key))
        {
            // Visible est l'état normal : rien à écrire tant que Préau n'a jamais caché le compte.
            object? current = key?.GetValue(accountName);
            if (isVisible ? current is null or 1 : current is 0)
            {
                return;
            }
        }

        new RegistryEditor(journal).Set(Key, accountName, isVisible ? 1 : 0, RegistryValueKind.DWord);
    }
}
