using Avalonia.Threading;
using Stramp.App.ViewModels;
using Stramp.Core.Models;
using Stramp.Core.Playback;
using Stramp.Remote;

namespace Stramp.App.Services;

/// <summary>Answers the phone remote's questions and carries out its commands on the main view model.</summary>
/// <remarks>
/// The server calls in from its connection threads. Every read of view-model state and every command is
/// marshalled onto the UI thread, while sorting and searching a source and reading artwork run off it.
/// <see cref="CaptureState"/> and <see cref="CaptureUpNext"/> must themselves be called on the UI thread.
/// A song id that does not name a track of the library or of the queue is ignored, so a phone can never
/// make Stramp open some other file.
/// </remarks>
public sealed class RemotePlayerAdapter(MainWindowViewModel vm) : IRemotePlayer
{
    private readonly RemoteSongLists _lists = new();
    private readonly RemoteArtwork _artwork = new();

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
        vm.PlayingSourceName);

    public IReadOnlyList<RemoteQueueEntry> CaptureUpNext() =>
        vm.QueueRows.Select(row => new RemoteQueueEntry(ToRemote(row.Song), row.IsQueued)).ToList();

    public Task<RemoteState> GetStateAsync() => OnUiThread(CaptureState);

    public Task<IReadOnlyList<RemoteQueueEntry>> GetUpNextAsync() => OnUiThread(CaptureUpNext);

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

    public void Execute(RemoteCommand command) => Dispatcher.UIThread.Post(() => Run(command));

    private void Run(RemoteCommand command)
    {
        switch (command.Cmd)
        {
            case RemoteCommandKind.PlayPause:
                vm.PlayPauseCommand.Execute(null);
                break;
            case RemoteCommandKind.Next:
                vm.NextCommand.Execute(null);
                break;
            case RemoteCommandKind.Previous:
                vm.PreviousCommand.Execute(null);
                break;
            case RemoteCommandKind.Seek when command.Value is { } seconds && vm.HasCurrentSong:
                vm.EndSeek(Math.Clamp(seconds, 0, vm.DurationSeconds));
                break;
            case RemoteCommandKind.Volume when command.Value is { } volume:
                vm.Volume = Math.Clamp(Math.Round(volume), 0, 100);
                break;
            case RemoteCommandKind.Mute:
                vm.ToggleMuteCommand.Execute(null);
                break;
            case RemoteCommandKind.Shuffle:
                vm.ToggleShuffleCommand.Execute(null);
                break;
            case RemoteCommandKind.Loop:
                vm.ToggleLoopCommand.Execute(null);
                break;
            case RemoteCommandKind.Jump:
                JumpTo(command.Index, command.Song);
                break;
            case RemoteCommandKind.PlaySong when vm.FindSource(command.Source ?? "") is { } source
                                                 && FindSong(command.Song) is { } song:
                vm.PlayFromSource(source, song);
                break;
            case RemoteCommandKind.PlaySource when vm.FindSource(command.Source ?? "") is { } source:
                vm.PlaySourceRowCommand.Execute(source);
                break;
            case RemoteCommandKind.Enqueue when FindSong(command.Song) is { } song:
                vm.AddToQueueCommand.Execute(new SongRow(song));
                break;
        }
    }

    private void JumpTo(int? index, string? songId)
    {
        if (index is not { } i || i < 0 || i >= vm.QueueRows.Count)
            return;

        var row = vm.QueueRows[i];
        if (RemoteSongId.FromPath(row.Song.Path) == songId)
            vm.JumpToQueueRowCommand.Execute(row);
    }

    private Song? FindSong(string? songId) =>
        RemoteSongId.ToPath(songId) is { } path ? vm.FindSong(path) : null;

    private static RemoteSong ToRemote(Song song) => new(
        RemoteSongId.FromPath(song.Path), song.Title, song.Artist, song.Album, song.Duration.TotalSeconds);

    private static Task<T> OnUiThread<T>(Func<T> read) => Dispatcher.UIThread.InvokeAsync(read).GetTask();
}
