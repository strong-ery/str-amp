namespace Stramp.Remote;

/// <summary>What the phone remote's server asks of the player it controls.</summary>
/// <remarks>
/// The server calls every member from its own connection threads, never the UI thread, and may call
/// several at once; an implementation marshals onto whatever thread owns its state. Song ids are the
/// ones it hands out itself (see <see cref="RemoteSongId"/>), and an id or source it does not recognise
/// is answered with nothing rather than an error. <see cref="Execute"/> returns at once: its effect
/// reaches phones through the next published state.
/// </remarks>
public interface IRemotePlayer
{
    Task<RemoteState> GetStateAsync();

    Task<IReadOnlyList<RemoteQueueEntry>> GetUpNextAsync();

    Task<IReadOnlyList<RemoteSource>> GetSourcesAsync();

    Task<RemoteSongPage> GetSongsAsync(string source, string query, int offset, int limit);

    Task<byte[]?> GetArtAsync(string songId, RemoteArtSize size);

    void Execute(RemoteCommand command);
}
