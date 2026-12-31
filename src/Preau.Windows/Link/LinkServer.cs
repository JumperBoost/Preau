using System.IO.Pipes;
using System.Security.AccessControl;
using System.Security.Principal;
using Preau.Core;
using Preau.Core.Link;

namespace Preau.Windows.Link;

/// <summary>Le compte qui fait une demande, d'après Windows et non d'après ce qu'il dit.</summary>
public sealed record Caller(string Sid, bool IsAdministrator);

/// <summary>Le côté « service » du canal. Fermé au réseau.</summary>
public sealed class LinkServer(Func<Request, Caller, Task<Reply>> handle, Action<string> log, string pipeName = LinkProtocol.PipeName)
{
    private const int Listeners = 4;

    // Un programme qui se connecte sans rien demander, ou sans lire la réponse, ne doit pas occuper le canal.
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(5);

    public Task RunAsync(CancellationToken stop) => Task.WhenAll(Enumerable.Range(0, Listeners).Select(_ => ListenAsync(stop)));

    private async Task ListenAsync(CancellationToken stop)
    {
        while (!stop.IsCancellationRequested)
        {
            try
            {
                NamedPipeServerStream pipe = Create();
                await using (pipe.ConfigureAwait(false))
                {
                    await pipe.WaitForConnectionAsync(stop).ConfigureAwait(false);
                    await AnswerAsync(pipe, stop).ConfigureAwait(false);
                }
            }
            catch (OperationCanceledException) when (stop.IsCancellationRequested)
            {
                return;
            }
            catch (Exception e) when (e is IOException or OperationCanceledException or UnauthorizedAccessException or System.Text.Json.JsonException or InvalidDataException)
            {
                log($"Canal : {e.Message}");
                await Task.Delay(200, CancellationToken.None).ConfigureAwait(false);
            }
        }
    }

    private async Task AnswerAsync(NamedPipeServerStream pipe, CancellationToken stop)
    {
        Request? request;
        using (CancellationTokenSource timeout = CancellationTokenSource.CreateLinkedTokenSource(stop))
        {
            timeout.CancelAfter(Patience);
            request = await LinkProtocol.ReadAsync(pipe, PreauJsonContext.Default.Request, timeout.Token).ConfigureAwait(false);
        }

        if (request is null)
        {
            return;
        }

        Reply reply;
        try
        {
            reply = await handle(request, Identify(pipe)).ConfigureAwait(false);
        }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            log($"{request.Kind} : {e.Message}");
            reply = Reply.Failure(e.Message);
        }

        using (CancellationTokenSource timeout = CancellationTokenSource.CreateLinkedTokenSource(stop))
        {
            timeout.CancelAfter(Patience);
            await LinkProtocol.WriteAsync(pipe, reply, PreauJsonContext.Default.Reply, timeout.Token).ConfigureAwait(false);

            // L'écran ferme dès qu'il a tout lu. Fermer avant lui effacerait la fin de la réponse.
            _ = await pipe.ReadAsync(new byte[1], timeout.Token).ConfigureAwait(false);
        }
    }

    private static Caller Identify(NamedPipeServerStream pipe)
    {
        Caller? caller = null;
        pipe.RunAsClient(() =>
        {
            using WindowsIdentity identity = WindowsIdentity.GetCurrent(TokenAccessLevels.Query);
            bool administrator = new WindowsPrincipal(identity).IsInRole(WindowsBuiltInRole.Administrator);
            caller = new Caller(identity.User!.Value, administrator);
        });
        return caller!;
    }

    private NamedPipeServerStream Create()
    {
        PipeSecurity security = new();
        security.AddAccessRule(new PipeAccessRule(new SecurityIdentifier(WellKnownSidType.NetworkSid, null), PipeAccessRights.FullControl, AccessControlType.Deny));
        security.AddAccessRule(new PipeAccessRule(new SecurityIdentifier(WellKnownSidType.LocalSystemSid, null), PipeAccessRights.FullControl, AccessControlType.Allow));
        security.AddAccessRule(new PipeAccessRule(new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, null), PipeAccessRights.FullControl, AccessControlType.Allow));
        security.AddAccessRule(new PipeAccessRule(new SecurityIdentifier(WellKnownSidType.InteractiveSid, null), PipeAccessRights.ReadWrite, AccessControlType.Allow));
        return NamedPipeServerStreamAcl.Create(
            pipeName, PipeDirection.InOut, NamedPipeServerStream.MaxAllowedServerInstances, PipeTransmissionMode.Byte, PipeOptions.Asynchronous, 0, 0, security);
    }
}
