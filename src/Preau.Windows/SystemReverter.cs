using System.Globalization;
using Preau.Core.Changes;
using Preau.Windows.Accounts;
using Preau.Windows.Filter;
using Preau.Windows.Registry;
using Preau.Windows.Services;

namespace Preau.Windows;

/// <summary>Remet chaque réglage de Windows comme avant l'installation.</summary>
public sealed class SystemReverter : IChangeReverter
{
    public void Revert(SystemChange change)
    {
        switch (change.Kind)
        {
            case ChangeKind.RegistryValue:
                RegistryEditor.RevertValue(change);
                break;
            case ChangeKind.RegistryKey:
                RegistryEditor.RevertKey(change);
                break;
            case ChangeKind.ServiceStart:
                WindowsServices.SetStart(change.Target, uint.Parse(change.Previous!, CultureInfo.InvariantCulture));
                break;
            case ChangeKind.SoftwareFilter:
                SoftwareFilter.Remove();
                break;
            case ChangeKind.ClosedPlace:
                ClosedPlaces.Reopen(change.Target, change.Name!);
                break;
            case ChangeKind.Account:
                ExamAccount.Delete(change.Target);
                break;
            default:
                throw new NotSupportedException($"Changement inconnu : {change.Kind}.");
        }
    }
}
