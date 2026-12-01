using Avalonia.Threading;
using Stramp.App.ViewModels;
using Stramp.Core.Models;
using Stramp.Core.Playback;
using Stramp.Remote;

namespace Stramp.App.Services;

/// <summary>Answers the phone remote's questions and hands its commands to the main view model.</summary>
/// <remarks>
/// The server calls in from its connection threads. Every read of view-model state is marshalled onto the
/// UI thread, and so is every command, which <see cref="RemoteCommandRunner"/> carries out; sorting and
/// searching a source and reading artwork run off it. <see cref="CaptureState"/>,
/// <see cref="CaptureUpNext"/> and <see cref="CaptureLyrics"/> must themselves be called on the UI thread.
/// A song id that does not name a track of the library or of the queue is ignored, so a phone can never
/// make Stramp open some other file. Listing the devices re-enumerates them, as opening the desktop's
/// device picker does.
/// </remarks>
public sealed class RemotePlayerAdapter(MainWindowViewModel vm) : IRemotePlayer
{
    private readonly RemoteSongLists _lists = new();
    private readonly RemoteArtwork _artwork = new();
    private readonly RemoteCommandRunner _commands = new(vm);

    public RemoteState CaptureState() => new(
        vm.CurrentSong is { } song ? ToRemote(song) : null,
        vm.IsPlaying,
        vm.LivePositionSeconds,
        vm.Volume,
        vm.IsMuted,
        vm.Shuffled,
        vm.LoopMode switch
        {
            LoopMode.Playlist => RemoteLoopMode.Playlist,
            LoopMode.Track => RemoteLoopMode.Track,
            _ => RemoteLoopMode.Off,
        },
        vm.PlayingSourceName,
        vm.SelectedOutputDevice?.Name ?? "");

    public IReadOnlyList<RemoteQueueEntry> CaptureUpNext() =>
        vm.QueueRows.Select(row => new RemoteQueueEntry(ToRemote(row.Song), row.IsQueued)).ToList();

    public RemoteLyrics CaptureLyrics() => new(
        vm.CurrentSong is { } song ? RemoteSongId.FromPath(song.Path) : null,
        vm.IsLyricsSynced,
        vm.IsLyricsLoading,
        vm.LyricsStatusText,
        vm.LyricsSourceText,
        vm.LyricLines.Select(line => new RemoteLyricLine(line.TimeSeconds, line.DisplayText)).ToList());

    public Task<RemoteState> GetStateAsync() => OnUiThread(CaptureState);

    public Task<IReadOnlyList<RemoteQueueEntry>> GetUpNextAsync() => OnUiThread(CaptureUpNext);

    public Task<RemoteLyrics> GetLyricsAsync() => OnUiThread(CaptureLyrics);

    public Task<IReadOnlyList<RemoteSource>> GetSourcesAsync() => OnUiThread<IReadOnlyList<RemoteSource>>(() =>
        vm.LibrarySources.Select(source => new RemoteSource(source.Name, source.Kind switch
        {
            LibrarySourceKind.AllSongs => RemoteSourceKind.AllSongs,
            LibrarySourceKind.Folder => RemoteSourceKind.Folder,
            _ => RemoteSourceKind.Playlist,
        }, source.Songs.Count)).ToList());

    public async Task<RemoteSongPage> GetSongsAsync(string source, string query, int offset, int limit)
    {
        var found = await OnUiThread(() => vm.FindSource(source) is { } row
            ? (Row: row, Identity: row.Songs, Songs: row.Songs.ToArray())
            : default);
        if (found.Row is null)
            return new RemoteSongPage(0, []);

        var songs = await Task.Run(() => _lists.Get(found.Row, found.Identity, found.Songs, query.Trim()));
        return new RemoteSongPage(songs.Count, songs.Skip(offset).Take(limit).Select(ToRemote).ToList());
    }

    public async Task<byte[]?> GetArtAsync(string songId, RemoteArtSize size)
    {
        if (RemoteSongId.ToPath(songId) is not { } path || await OnUiThread(() => vm.FindSong(path)) is null)
            return null;

        return await _artwork.GetAsync(path, size);
    }

    public Task<IReadOnlyList<RemotePlaylist>> GetPlaylistsAsync(string songId)
    {
        var path = RemoteSongId.ToPath(songId);
        return OnUiThread<IReadOnlyList<RemotePlaylist>>(() => vm.GetAllPlaylists()
            .Select(playlist => new RemotePlaylist(playlist.Name, playlist.Songs.Count, path is not null
                && playlist.Songs.Any(song => string.Equals(song.Path, path, StringComparison.OrdinalIgnoreCase))))
            .ToList());
    }

    public Task<IReadOnlyList<RemoteDevice>> GetDevicesAsync() => OnUiThread<IReadOnlyList<RemoteDevice>>(() =>
    {
        vm.RefreshOutputDevicesCommand.Execute(null);
        return vm.OutputDevices
            .Select(device => new RemoteDevice(device.Id ?? "", device.Name, device == vm.SelectedOutputDevice))
            .ToList();
    });

    public void Execute(RemoteCommand command) => Dispatcher.UIThread.Post(() => _commands.Run(command));

    private static RemoteSong ToRemote(Song song) => new(
        RemoteSongId.FromPath(song.Path), song.Title, song.Artist, song.Album, song.Duration.TotalSeconds);

    private static Task<T> OnUiThread<T>(Func<T> read) => Dispatcher.UIThread.InvokeAsync(read).GetTask();
}
