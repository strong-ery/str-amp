using Stramp.App.ViewModels;
using Stramp.Core.Library;
using Stramp.Core.Models;

namespace Stramp.App.Services;

/// <summary>A source's songs in play order, narrowed by a search, kept while a phone pages through them.</summary>
/// <remarks>
/// A phone asks for the same list a page at a time, and sorting or searching a source of a hundred
/// thousand songs takes real time, so the last sorted source and the last search of it are kept. A
/// source counts as unchanged while its song list is the same object with the same count, which is how
/// the library replaces a list when it changes. Callers pass a copy of the songs taken on the UI thread;
/// <see cref="Get"/> itself runs on any thread, one call at a time.
/// </remarks>
internal sealed class RemoteSongLists
{
    private readonly object _gate = new();
    private IReadOnlyList<Song>? _orderedFor;
    private int _orderedCount;
    private List<Song> _ordered = [];
    private string? _searchedFor;
    private List<Song> _searched = [];

    public IReadOnlyList<Song> Get(LibrarySourceRow source, IReadOnlyList<Song> identity, Song[] songs, string query)
    {
        lock (_gate)
        {
            if (!ReferenceEquals(_orderedFor, identity) || _orderedCount != songs.Length)
            {
                _ordered = MainWindowViewModel.SongsInPlayOrder(songs, source);
                _orderedFor = identity;
                _orderedCount = songs.Length;
                _searchedFor = null;
            }

            if (query.Length == 0)
                return _ordered;

            if (_searchedFor != query)
            {
                _searched = LibrarySearch.Rank(_ordered, query).ToList();
                _searchedFor = query;
            }

            return _searched;
        }
    }
}
