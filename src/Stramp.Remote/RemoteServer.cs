using System.Net;
using System.Net.Sockets;
using System.Net.WebSockets;
using Stramp.Core.Http;

namespace Stramp.Remote;

/// <summary>The phone remote's server: one port on the local network serving the web app, its API and
/// its WebSocket.</summary>
/// <remarks>
/// Listens on every IPv4 interface. The web app's files are public, since they hold nothing of the
/// user's; <c>/api/*</c> and <c>/ws</c> need the pairing token, sent as <c>?k=</c> or as a bearer token,
/// and are refused with a 401 without it. Each connection answers one request and closes, except the
/// WebSocket, which stays open until the phone leaves or the server stops. <see cref="Start"/> throws a
/// <see cref="RemoteServerException"/> when the port cannot be opened. A phone that disconnects
/// mid-request is expected and ignored; anything else that goes wrong while answering a phone or pushing
/// an update ends that piece of work and is raised as <see cref="Failed"/>, on a connection thread.
/// Disposing stops listening and drops every phone.
/// </remarks>
public sealed class RemoteServer : IDisposable
{
    private static readonly TimeSpan HeadTimeout = TimeSpan.FromSeconds(10);

    private readonly TcpListener _listener;
    private readonly Func<string> _token;
    private readonly RemoteApi _api;
    private readonly RemoteWebSocketHub _hub;
    private readonly CancellationTokenSource _stop = new();

    public RemoteServer(IRemotePlayer player, int port, Func<string> token)
    {
        Port = port;
        _token = token;
        _listener = new TcpListener(IPAddress.Any, port);
        _api = new RemoteApi(player);
        _hub = new RemoteWebSocketHub(player);
    }

    public int Port { get; }

    public int ClientCount => _hub.Count;

    public event Action? ClientsChanged
    {
        add => _hub.ClientsChanged += value;
        remove => _hub.ClientsChanged -= value;
    }

    public event Action<Exception>? Failed;

    public void Start()
    {
        try
        {
            _listener.Start();
        }
        catch (SocketException ex) when (ex.SocketErrorCode is SocketError.AddressAlreadyInUse or SocketError.AccessDenied)
        {
            throw new RemoteServerException(
                $"Another program is using port {Port}, so the phone remote can't start.", ex);
        }

        _ = ReportFailuresAsync(AcceptAsync());
    }

    public void PublishState(RemoteState state) =>
        _ = ReportFailuresAsync(_hub.BroadcastAsync(RemoteJson.StateMessage(state)));

    public void PublishUpNext(IReadOnlyList<RemoteQueueEntry> items) =>
        _ = ReportFailuresAsync(_hub.BroadcastAsync(RemoteJson.UpNextMessage(items)));

    public void PublishLyrics(RemoteLyrics lyrics) =>
        _ = ReportFailuresAsync(_hub.BroadcastAsync(RemoteJson.LyricsMessage(lyrics)));

    public void DisconnectAll() => _hub.CloseAll();

    private async Task AcceptAsync()
    {
        while (!_stop.IsCancellationRequested)
        {
            TcpClient client;
            try
            {
                client = await _listener.AcceptTcpClientAsync(_stop.Token);
            }
            catch (SocketException) when (!_stop.IsCancellationRequested)
            {
                // A connection that was reset before it could be accepted; the listener carries on.
                continue;
            }
            catch (Exception ex) when (ex is OperationCanceledException or ObjectDisposedException or SocketException)
            {
                // The server is stopping, which closes the listener under this wait; nothing more is accepted.
                return;
            }

            _ = ReportFailuresAsync(ServeAsync(client));
        }
    }

    // For work nothing awaits: what it throws, past the network errors handled where they happen, is a
    // fault that would otherwise vanish.
    private async Task ReportFailuresAsync(Task work)
    {
        try
        {
            await work;
        }
        catch (Exception ex)
        {
            Failed?.Invoke(ex);
        }
    }

    private async Task ServeAsync(TcpClient client)
    {
        using var _ = client;
        client.NoDelay = true;
        try
        {
            var stream = client.GetStream();
            HttpRequestHead? head;
            using (var timeout = CancellationTokenSource.CreateLinkedTokenSource(_stop.Token))
            {
                timeout.CancelAfter(HeadTimeout);
                head = await HttpRequestHead.ReadAsync(stream, timeout.Token);
            }

            if (head is null)
                await HttpResponses.SendTextAsync(stream, 400, "Bad request", _stop.Token);
            else
                await RouteAsync(stream, head);
        }
        catch (Exception ex) when (ex is IOException or SocketException or WebSocketException
                                       or OperationCanceledException or ObjectDisposedException)
        {
            // The phone went away mid-request or the server is stopping; there is no one left to answer.
        }
    }

    private Task RouteAsync(Stream stream, HttpRequestHead head)
    {
        var ct = _stop.Token;
        if (head.Method != "GET")
            return HttpResponses.SendTextAsync(stream, 405, "Only GET is supported.", ct);

        var isApi = head.Path.StartsWith("/api/", StringComparison.Ordinal);
        if (!isApi && head.Path != "/ws")
            return RemoteWebAssets.ServeAsync(stream, head.Path, ct);

        if (!RemoteToken.Matches(_token(), head.Query["k"] ?? BearerToken(head)))
            return HttpResponses.SendTextAsync(stream, 401,
                "This phone isn't paired with Stramp. Scan the code in Stramp's settings again.", ct);

        return isApi ? _api.ServeAsync(stream, head, ct) : _hub.ServeAsync(stream, head, ct);
    }

    private static string? BearerToken(HttpRequestHead head) =>
        head.Header("Authorization") is { } value && value.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase)
            ? value["Bearer ".Length..].Trim()
            : null;

    public void Dispose()
    {
        _stop.Cancel();
        _listener.Stop();
        _hub.CloseAll();
    }
}
