using System.ServiceProcess;
using Preau.Core;
using Preau.Windows.Host;

ServiceBase.Run(new PreauWindowsService());

/// <summary>Le lien entre Windows et <see cref="PreauHost"/>.</summary>
internal sealed class PreauWindowsService : ServiceBase
{
    private PreauHost? _host;

    public PreauWindowsService()
    {
        ServiceName = PreauHost.ServiceName;
        CanHandleSessionChangeEvent = true;
        CanHandlePowerEvent = true;
        CanShutdown = true;
        AutoLog = false;
    }

    protected override void OnStart(string[] args)
    {
        _host = new PreauHost(PreauPaths.Default);
        _host.Start();
    }

    protected override void OnSessionChange(SessionChangeDescription changeDescription) => _host?.OnSessionChange();

    protected override bool OnPowerEvent(PowerBroadcastStatus powerStatus)
    {
        _host?.OnSessionChange();
        return true;
    }

    protected override void OnStop() => _host?.Dispose();

    protected override void OnShutdown() => _host?.Dispose();
}
