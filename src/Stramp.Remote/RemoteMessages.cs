namespace Stramp.Remote;

/// <summary>One track as a phone sees it.</summary>
/// <remarks>
/// <see cref="Id"/> is opaque to the phone and is what it sends back to play, queue or fetch the art
/// of this track. <see cref="Duration"/> is in seconds.
/// </remarks>
public sealed record RemoteSong(string Id, string Title, string Artist, string Album, double Duration);

/// <summary>A source a phone can browse and play: All Songs, a library folder, or a playlist.</summary>
/// <remarks>
/// Sources are named uniquely, so <see cref="Name"/> is also how a phone refers to one. <see cref="Kind"/>
/// only decides the icon a phone draws.
/// </remarks>
public sealed record RemoteSource(string Name, RemoteSourceKind Kind, int Count);

/// <summary>Which kind of library source a <see cref="RemoteSource"/> is.</summary>
/// <remarks>Serialized in camelCase like every other value on the wire.</remarks>
public enum RemoteSourceKind
{
    AllSongs,
    Folder,
    Playlist,
}

/// <summary>One page of a source's songs, in the order the source plays them.</summary>
/// <remarks>
/// <see cref="Total"/> counts every song that matched, so a phone knows whether to ask for another page.
/// </remarks>
public sealed record RemoteSongPage(int Total, IReadOnlyList<RemoteSong> Songs);

/// <summary>An entry of the up-next list, starting with the playing track.</summary>
/// <remarks>
/// <see cref="Queued"/> marks a track that was added to the queue by hand rather than drawn from the
/// playing source.
/// </remarks>
public sealed record RemoteQueueEntry(RemoteSong Song, bool Queued);

/// <summary>Everything the now-playing screen of a phone shows.</summary>
/// <remarks>
/// <see cref="Position"/> is the playback position in seconds when the state was taken; a phone advances
/// it itself while <see cref="IsPlaying"/> and is sent a fresh state on every seek. <see cref="Volume"/> is
/// 0-100. <see cref="Source"/> names the source the queue is drawn from.
/// </remarks>
public sealed record RemoteState(
    RemoteSong? Song,
    bool IsPlaying,
    double Position,
    double Volume,
    bool Muted,
    bool Shuffle,
    RemoteLoopMode Loop,
    string Source);

/// <summary>How playback repeats, as a phone shows it.</summary>
/// <remarks>Mirrors the player's own loop modes one to one.</remarks>
public enum RemoteLoopMode
{
    Off,
    Playlist,
    Track,
}

/// <summary>Which rendition of a track's cover art a phone wants.</summary>
/// <remarks>Thumbnails are small enough to load a whole list of them; full art is the original picture.</remarks>
public enum RemoteArtSize
{
    Full,
    Thumbnail,
}

/// <summary>Something a phone asks the player to do.</summary>
/// <remarks>
/// Only the fields a <see cref="Cmd"/> needs are set: <see cref="Value"/> carries seconds for a seek and
/// 0-100 for a volume; <see cref="Song"/> and <see cref="Source"/> name what to play or queue;
/// <see cref="Index"/> is a position in the up-next list, checked against <see cref="Song"/> so a tap on a
/// list that has since moved does nothing.
/// </remarks>
public sealed record RemoteCommand(
    RemoteCommandKind Cmd,
    double? Value = null,
    string? Source = null,
    string? Song = null,
    int? Index = null);

/// <summary>The commands a phone can send.</summary>
/// <remarks>Toggles (mute, shuffle, loop) flip or step the player's current setting.</remarks>
public enum RemoteCommandKind
{
    PlayPause,
    Next,
    Previous,
    Seek,
    Volume,
    Mute,
    Shuffle,
    Loop,
    Jump,
    PlaySong,
    PlaySource,
    Enqueue,
}
