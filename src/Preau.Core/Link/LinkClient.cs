using System.IO.Pipes;
using System.Security.Principal;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;

namespace Preau.Core.Link;

/// <summary>Des messages JSON précédés de leur taille, sur un canal nommé de Windows.</summary>
public static class LinkProtocol
{
    public const string PipeName = "Preau";

    private const int Limit = 1024 * 1024;

    public static async Task WriteAsync<T>(Stream stream, T message, JsonTypeInfo<T> type, CancellationToken stop)
    {
        byte[] body = JsonSerializer.SerializeToUtf8Bytes(message, type);
        byte[] framed = new byte[body.Length + 4];
        BitConverter.TryWriteBytes(framed, body.Length);
        body.CopyTo(framed, 4);
        await stream.WriteAsync(framed, stop).ConfigureAwait(false);
        await stream.FlushAsync(stop).ConfigureAwait(false);
    }

    /// <returns>Null si l'autre côté a fermé le canal.</returns>
    public static async Task<T?> ReadAsync<T>(Stream stream, JsonTypeInfo<T> type, CancellationToken stop)
        where T : class
    {
        byte[] size = new byte[4];
        if (await stream.ReadAtLeastAsync(size, 4, throwOnEndOfStream: false, stop).ConfigureAwait(false) < 4)
        {
            return null;
        }

        int length = BitConverter.ToInt32(size);
        if (length is < 0 or > Limit)
        {
            throw new InvalidDataException("Message refusé : taille impossible.");
        }

        byte[] body = new byte[length];
        await stream.ReadExactlyAsync(body, stop).ConfigureAwait(false);
        return JsonSerializer.Deserialize(body, type);
    }
}

/// <summary>Le côté « écrans » du canal. Une connexion par demande : le service peut redémarrer entre deux.</summary>
public sealed class LinkClient(string pipeName = LinkProtocol.PipeName)
{
    private static readonly TimeSpan ConnectionTimeout = TimeSpan.FromSeconds(5);

    /// <summary>Ne lève jamais d'erreur : un service absent donne une réponse en échec.</summary>
    public async Task<Reply> SendAsync(Request request, TimeSpan? timeout = null)
    {
        using CancellationTokenSource stop = new(timeout ?? TimeSpan.FromSeconds(20));
        try
        {
            // « Identification » : le service peut savoir qui demande, pas agir à sa place.
            NamedPipeClientStream pipe = new(".", pipeName, PipeDirection.InOut, PipeOptions.Asynchronous, TokenImpersonationLevel.Identification);
            await using (pipe.ConfigureAwait(false))
            {
                await pipe.ConnectAsync(ConnectionTimeout, stop.Token).ConfigureAwait(false);
                await LinkProtocol.WriteAsync(pipe, request, PreauJsonContext.Default.Request, stop.Token).ConfigureAwait(false);
                return await LinkProtocol.ReadAsync(pipe, PreauJsonContext.Default.Reply, stop.Token).ConfigureAwait(false)
                    ?? Reply.Failure("Préau n'a pas répondu.");
            }
        }
        catch (Exception e) when (e is IOException or TimeoutException or OperationCanceledException or UnauthorizedAccessException or JsonException)
        {
            return Reply.Failure("Préau ne répond pas.");
        }
    }
}
