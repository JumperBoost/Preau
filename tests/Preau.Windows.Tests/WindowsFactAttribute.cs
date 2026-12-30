using System.Security.Principal;

namespace Preau.Windows.Tests;

/// <summary>Un essai qui change Windows : ignoré hors d'une machine jetable, pour ne jamais toucher au PC de quelqu'un.</summary>
[AttributeUsage(AttributeTargets.Method)]
public sealed class WindowsFactAttribute : FactAttribute
{
    public WindowsFactAttribute()
    {
        if (Environment.GetEnvironmentVariable("PREAU_MACHINE_JETABLE") != "1")
        {
            Skip = "Réservé à une machine jetable.";
        }
        else if (!OperatingSystem.IsWindows() || !WindowsIdentity.GetCurrent().IsSystem)
        {
            Skip = "Demande les droits du système.";
        }
    }
}
