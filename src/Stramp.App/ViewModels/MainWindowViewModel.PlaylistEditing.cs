using Stramp.App.Services;
using CommunityToolkit.Mvvm.Input;
using Stramp.Core.Library;
using Stramp.Core.Models;
using Stramp.Core.Settings;

namespace Stramp.App.ViewModels;
public partial class MainWindowViewModel
{
    // Adds to the playlist of that name, making it (and its .m3u8) when there is none yet.
    public void AddToPlaylist(string name, Song song)
    {
        var existing = GetAllPlaylists().FirstOrDefault(p =>
            string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase));
        AddSongToPlaylistCore(existing?.Name ?? name, song, existing is null ? DetermineM3u8Path(name) : existing.FilePath);
    }

    public void AddSongToPlaylistCore(string playlistName, Song song, string? filePath = null)
    {
        var saved = _settings.Playlists.FirstOrDefault(p =>
            string.Equals(p.Name, playlistName, StringComparison.OrdinalIgnoreCase));

        if (saved is null)
        {
            var discovered = _discoveredPlaylists.FirstOrDefault(p =>
                string.Equals(p.Name, playlistName, StringComparison.OrdinalIgnoreCase));

            saved = new SavedPlaylist
            {
                Name = playlistName,
                FilePath = filePath ?? discovered?.FilePath,
                SongPaths = discovered?.Songs.Select(s => s.Path).ToList() ?? [],
            };
            _settings.Playlists.Add(saved);
        }

        if (!saved.SongPaths.Any(p => string.Equals(p, song.Path, StringComparison.OrdinalIgnoreCase)))
            saved.SongPaths.Add(song.Path);

        if (string.IsNullOrEmpty(saved.FilePath) && !string.IsNullOrEmpty(filePath))
            saved.FilePath = filePath;

        if (!string.IsNullOrEmpty(saved.FilePath))
        {
            try
            {
                var resolvedSongs = PlaylistScanner.ResolveSongs(saved.SongPaths, _library);
                PlaylistWriter.Write(saved.FilePath, resolvedSongs);
            }
            catch (Exception ex)
            {
                StatusText = $"Could not save playlist file: {ex.Message}";
            }
        }

        SettingsService.Save(_settings);

        if (string.Equals(CurrentSourceName, playlistName, StringComparison.OrdinalIgnoreCase))
        {
            var resolvedSongs = PlaylistScanner.ResolveSongs(saved.SongPaths, _library);
            _activeSongs = [.. resolvedSongs];
            SyncPlaybackSourceWithView();
            UpdateDisplayedSongs();
        }

        PopulateSources();
    }

    [RelayCommand]
    public void RemoveSongFromCurrentPlaylist(SongRow? row)
    {
        if (row is null || CurrentSourceKind != LibrarySourceKind.Playlist)
            return;

        var playlistName = CurrentSourceName;
        var saved = _settings.Playlists.FirstOrDefault(p =>
            string.Equals(p.Name, playlistName, StringComparison.OrdinalIgnoreCase));

        if (saved is null)
        {
            var discovered = _discoveredPlaylists.FirstOrDefault(p =>
                string.Equals(p.Name, playlistName, StringComparison.OrdinalIgnoreCase));
            if (discovered is not null)
            {
                saved = new SavedPlaylist
                {
                    Name = playlistName,
                    FilePath = discovered.FilePath,
                    SongPaths = discovered.Songs.Select(s => s.Path).ToList(),
                };
                _settings.Playlists.Add(saved);
            }
        }

        if (saved is not null)
        {
            saved.SongPaths.RemoveAll(p => string.Equals(p, row.Song.Path, StringComparison.OrdinalIgnoreCase));
            if (!string.IsNullOrEmpty(saved.FilePath))
            {
                try
                {
                    var resolvedSongs = PlaylistScanner.ResolveSongs(saved.SongPaths, _library);
                    PlaylistWriter.Write(saved.FilePath, resolvedSongs);
                }
                catch (Exception ex)
                {
                    StatusText = $"Could not save playlist file: {ex.Message}";
                }
            }
            SettingsService.Save(_settings);
        }

        _activeSongs.RemoveAll(s => string.Equals(s.Path, row.Song.Path, StringComparison.OrdinalIgnoreCase));
        SyncPlaybackSourceWithView();
        UpdateDisplayedSongs();
        PopulateSources();
        StatusText = $"Removed '{row.Title}' from {playlistName}";
    }

    [RelayCommand]
    public void DeletePlaylist(LibrarySourceRow? row)
    {
        if (row is null || !row.IsPlaylist)
            return;

        var name = row.Name;
        _settings.Playlists.RemoveAll(p => string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase));
        _discoveredPlaylists.RemoveAll(p => string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase));

        if (!string.IsNullOrEmpty(row.FilePath) && File.Exists(row.FilePath))
        {
            try
            {
                File.Delete(row.FilePath);
            }
            catch (Exception ex)
            {
                StatusText = $"Could not delete playlist file: {ex.Message}";
            }
        }

        SettingsService.Save(_settings);
        PlaylistCoverStore.Delete(name);
        _customCovers.Remove(name);

        if (string.Equals(CurrentSourceName, name, StringComparison.OrdinalIgnoreCase))
        {
            CurrentSourceName = "All Songs";
            _activeSongs = [.. _library];
            IsBrowsingSources = true;
            SearchText = "";
            UpdateSortOptionsForCurrentSource();
            UpdateDisplayedSongs();
        }

        PopulateSources();
        StatusText = $"Deleted playlist '{name}'";
    }

}
