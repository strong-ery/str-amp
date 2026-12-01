using System.Net.WebSockets;

namespace Stramp.Remote;

/// <summary>One phone's open WebSocket.</summary>
/// <remarks>
/// Sends are serialized, since a WebSocket allows only one at a time, and each gets five seconds: a phone
/// that cannot keep up (asleep, out of range) is aborted rather than allowed to stall the others.
/// Aborting ends the phone's receive loop, which removes it from the hub.
/// </remarks>
internal sealed class RemoteClient(WebSocket socket)
{
    private static readonly TimeSpan SendTimeout = TimeSpan.FromSeconds(5);
    private readonly SemaphoreSlim _sending = new(1, 1);

    public WebSocket Socket { get; } = socket;

    public async Task<bool> TrySendAsync(byte[] message)
    {
        using var timeout = new CancellationTokenSource(SendTimeout);
        try
        {
            await _sending.WaitAsync(timeout.Token);
            try
            {
                await Socket.SendAsync(message, WebSocketMessageType.Text, endOfMessage: true, timeout.Token);
                return true;
            }
            finally
            {
                _sending.Release();
            }
        }
        catch (Exception ex) when (ex is WebSocketException or OperationCanceledException or ObjectDisposedException)
        {
            Abort();
            return false;
        }
    }

    public void Abort() => Socket.Abort();
}
