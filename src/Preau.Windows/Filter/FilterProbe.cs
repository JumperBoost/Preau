using Microsoft.Win32.SafeHandles;
using Preau.Windows.Accounts;
using Preau.Windows.Sessions;

namespace Preau.Windows.Filter;

public enum ProbeResult
{
    Allowed,
    Blocked,
    Missing,
    Failed,
}

/// <summary>Demande vraiment à Windows ce que le compte de contrôle peut ouvrir, sans rien ouvrir à l'écran.</summary>
public sealed class FilterProbe(string accountName) : IDisposable
{
    private const int BlockedByPolicy = 1260;

    private readonly SafeAccessTokenHandle _token = AccountToken.Open(accountName);

    /// <summary>Code d'erreur de Windows au dernier essai, pour le rapport.</summary>
    public int LastError { get; private set; }

    public ProbeResult Test(string program)
    {
        if (!File.Exists(program))
        {
            return ProbeResult.Missing;
        }

        LastError = UserProcess.TryStart(_token, program, "", UserProcess.Desktop.Probe).Error;
        return LastError switch
        {
            0 => ProbeResult.Allowed,
            BlockedByPolicy => ProbeResult.Blocked,
            _ => ProbeResult.Failed,
        };
    }

    /// <summary>Attend que Windows applique le filtre qui vient d'être posé.</summary>
    public bool WaitFor(string program, ProbeResult expected, TimeSpan timeout)
    {
        long limit = Environment.TickCount64 + (long)timeout.TotalMilliseconds;
        while (Test(program) != expected)
        {
            if (Environment.TickCount64 > limit)
            {
                return false;
            }

            Thread.Sleep(500);
        }

        return true;
    }

    public void Dispose() => _token.Dispose();
}
