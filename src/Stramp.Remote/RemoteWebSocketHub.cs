using System.Collections.Concurrent;
using System.Net.WebSockets;
using System.Security.Cryptography;
using System.Text;
using Stramp.Core.Http;

namespace Stramp.Remote;

/// <summary>Keeps every connected phone's WebSocket: greets it, reads its commands, and pushes updates.</summary>
/// <remarks>
/// A phone that connects is sent the current state, up-next list and lyrics straight away, then whatever is
/// broadcast. Each text message it sends is one <see cref="RemoteCommand"/>; messages over 64 KB close
/// the socket and anything unparseable is ignored. <see cref="ClientsChanged"/> fires on a connection
/// thread whenever a phone joins or leaves.
/// </remarks>
internal sealed class RemoteWebSocketHub(IRemotePlayer player)
{
    private const string HandshakeGuid = "258EAFA5-E914-47DA-95CA-C5AB0DC85B11";
    private const int MaxMessageBytes = 64 * 1024;
    private static readonly TimeSpan KeepAlive = TimeSpan.FromSeconds(15);

    private readonly ConcurrentDictionary<RemoteClient, byte> _clients = new();

    public int Count => _clients.Count;

    public event Action? ClientsChanged;

    public async Task ServeAsync(Stream stream, HttpRequestHead head, CancellationToken ct)
    {
        var key = head.Header("Sec-WebSocket-Key");
        if (key is null || !string.Equals(head.Header("Upgrade"), "websocket", StringComparison.OrdinalIgnoreCase))
        {
            await HttpResponses.SendTextAsync(stream, 400, "Expected a WebSocket upgrade.", ct);
            return;
        }

        var accept = Convert.ToBase64String(SHA1.HashData(Encoding.ASCII.GetBytes(key + HandshakeGuid)));
        await stream.WriteAsync(Encoding.ASCII.GetBytes(
            "HTTP/1.1 101 Switching Protocols\r\nUpgrade: websocket\r\nConnection: Upgrade\r\n" +
            $"Sec-WebSocket-Accept: {accept}\r\n\r\n"), ct);

        using var socket = WebSocket.CreateFromStream(stream,
            new WebSocketCreationOptions { IsServer = true, KeepAliveInterval = KeepAlive });
        var client = new RemoteClient(socket);
        _clients[client] = 0;
        ClientsChanged?.Invoke();
        try
        {
            await client.TrySendAsync(RemoteJson.StateMessage(await player.GetStateAsync()));
            await client.TrySendAsync(RemoteJson.UpNextMessage(await player.GetUpNextAsync()));
            await client.TrySendAsync(RemoteJson.LyricsMessage(await player.GetLyricsAsync()));
            await ReceiveAsync(client, ct);
        }
        finally
        {
            _clients.TryRemove(client, out _);
            ClientsChanged?.Invoke();
        }
    }

    public async Task BroadcastAsync(byte[] message)
    {
        await Task.WhenAll(_clients.Keys.Select(client => client.TrySendAsync(message)));
    }

    public void CloseAll()
    {
        foreach (var client in _clients.Keys)
            client.Abort();
    }

    private async Task ReceiveAsync(RemoteClient client, CancellationToken ct)
    {
        var buffer = new byte[MaxMessageBytes];
        while (client.Socket.State == WebSocketState.Open)
        {
            var length = 0;
            ValueWebSocketReceiveResult result;
            do
            {
                if (length == buffer.Length)
                {
                    await client.Socket.CloseAsync(WebSocketCloseStatus.MessageTooBig, "Message too big", ct);
                    return;
                }

                result = await client.Socket.ReceiveAsync(buffer.AsMemory(length), ct);
                length += result.Count;
            } while (!result.EndOfMessage);

            if (result.MessageType == WebSocketMessageType.Close)
            {
                await client.Socket.CloseOutputAsync(WebSocketCloseStatus.NormalClosure, null, ct);
                return;
            }

            if (result.MessageType == WebSocketMessageType.Text
                && RemoteJson.ReadCommand(buffer.AsSpan(0, length)) is { } command)
                player.Execute(command);
        }
    }
}
