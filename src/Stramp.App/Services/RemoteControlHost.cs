using Avalonia.Threading;
using Stramp.App.ViewModels;
using Stramp.Remote;

namespace Stramp.App.Services;

/// <summary>Runs the phone remote's server while it is on, and keeps connected phones up to date.</summary>
/// <remarks>
/// <see cref="Start"/> opens the port on every network interface (throwing a
/// <see cref="RemoteServerException"/> when it cannot) and <see cref="Stop"/> closes it and drops every
/// phone. While a phone is connected, a timer on the UI thread compares the now-playing state with what
/// was last sent twice a second and pushes it when anything a phone shows has changed: the track,
/// play/pause, volume, shuffle, loop, output device, or a position that moved other than by playing (a
/// seek). The up-next list is pushed after the queue's rows change, and the lyrics after their lines or
/// status change. <see cref="ClientsChanged"/> fires on the UI thread,
/// and so does <see cref="Failed"/>, which carries anything the server could not answer or push.
/// </remarks>
public sealed class RemoteControlHost : IDisposable
{
    private static readonly TimeSpan PublishInterval = TimeSpan.FromMilliseconds(500);
    private const double SeekToleranceSeconds = 1.5;

    private readonly RemotePlayerAdapter _player;
    private readonly DispatcherTimer _timer;
    private RemoteServer? _server;
    private RemoteState? _sent;
    private DateTime _sentAtUtc;
    private bool _upNextChanged;
    private bool _lyricsChanged;

    public RemoteControlHost(MainWindowViewModel vm)
    {
        _player = new RemotePlayerAdapter(vm);
        _timer = new DispatcherTimer { Interval = PublishInterval };
        _timer.Tick += (_, _) => Publish();
        vm.QueueRows.CollectionChanged += (_, _) => _upNextChanged = true;
        vm.LyricLines.CollectionChanged += (_, _) => _lyricsChanged = true;
        vm.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName is nameof(MainWindowViewModel.IsLyricsSynced) or nameof(MainWindowViewModel.IsLyricsLoading)
                or nameof(MainWindowViewModel.LyricsStatusText) or nameof(MainWindowViewModel.LyricsSourceText))
                _lyricsChanged = true;
        };
    }

    public event Action? ClientsChanged;

    public event Action<Exception>? Failed;

    public int ClientCount => _server?.ClientCount ?? 0;

    public void Start(int port, Func<string> token)
    {
        Stop();
        var server = new RemoteServer(_player, port, token);
        server.Start();
        server.ClientsChanged += OnClientsChanged;
        server.Failed += OnFailed;
        _server = server;
    }

    public void Stop()
    {
        if (_server is not { } server)
            return;

        _server = null;
        server.ClientsChanged -= OnClientsChanged;
        server.Failed -= OnFailed;
        server.Dispose();
        _timer.Stop();
        ClientsChanged?.Invoke();
    }

    public void DisconnectAll() => _server?.DisconnectAll();

    private void OnClientsChanged() => Dispatcher.UIThread.Post(() =>
    {
        if (ClientCount == 0)
        {
            _timer.Stop();
        }
        else if (!_timer.IsEnabled)
        {
            // A joining phone is greeted with the current state by the server; start comparing from it.
            _sent = _player.CaptureState();
            _sentAtUtc = DateTime.UtcNow;
            _upNextChanged = false;
            _lyricsChanged = false;
            _timer.Start();
        }

        ClientsChanged?.Invoke();
    });

    private void OnFailed(Exception ex) => Dispatcher.UIThread.Post(() => Failed?.Invoke(ex));

    private void Publish()
    {
        if (_server is not { } server)
            return;

        var now = DateTime.UtcNow;
        var state = _player.CaptureState();
        if (_sent is null || HasChanged(_sent, state, now - _sentAtUtc))
        {
            _sent = state;
            _sentAtUtc = now;
            server.PublishState(state);
        }

        if (_upNextChanged)
        {
            _upNextChanged = false;
            server.PublishUpNext(_player.CaptureUpNext());
        }

        if (_lyricsChanged)
        {
            _lyricsChanged = false;
            server.PublishLyrics(_player.CaptureLyrics());
        }
    }

    private static bool HasChanged(RemoteState sent, RemoteState now, TimeSpan elapsed)
    {
        if (sent with { Position = 0 } != now with { Position = 0 })
            return true;

        var expected = sent.Position + (sent.IsPlaying ? elapsed.TotalSeconds : 0);
        return Math.Abs(now.Position - expected) > SeekToleranceSeconds;
    }

    public void Dispose() => Stop();
}
