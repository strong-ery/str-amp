using Stramp.Core.Models;

namespace Stramp.App.ViewModels;
public partial class MainWindowViewModel
{
    public PhoneRemoteViewModel Remote { get; }

    // The source the queue draws from, which need not be the one being browsed.
    public string PlayingSourceName => _playbackSourceName;

    // Only tracks of the library or the queue are found; any other path gives null.
    public Song? FindSong(string path) =>
        _libraryIndex.TryGetValue(path, out var song)
            ? song
            : _queue.Songs.FirstOrDefault(queued =>
                string.Equals(queued.Path, path, StringComparison.OrdinalIgnoreCase));

    // Pure, so it can run off the UI thread on a copy of the source's songs.
    public static List<Song> SongsInPlayOrder(IEnumerable<Song> songs, LibrarySourceRow source) =>
        SortSongs(songs, DefaultSort(source)).ToList();

    public void PlayFromSource(LibrarySourceRow source, Song song)
    {
        UsePlaybackSource(source.Songs, source.Name, DefaultSort(source));
        _queue.PlayFromLibrary(song, SortedPlaybackSongs, Shuffled);
        StartNormalizationWarmup();
        LoadCurrent();
    }
}
