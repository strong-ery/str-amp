using Stramp.App.ViewModels;
using Stramp.Core.Models;
using Stramp.Remote;

namespace Stramp.App.Services;

/// <summary>Carries out a phone's commands on the main view model.</summary>
/// <remarks>
/// <see cref="Run"/> must be called on the UI thread. Each command goes through the same view-model command
/// or method the desktop's own button or menu uses, so it behaves exactly as it would there. A command
/// naming a song, source, up-next entry or device that is not there (or no longer there) does nothing.
/// </remarks>
internal sealed class RemoteCommandRunner(MainWindowViewModel vm)
{
    public void Run(RemoteCommand command)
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
            case RemoteCommandKind.Jump when QueueRowAt(command.Index, command.Song) is { } row:
                vm.JumpToQueueRowCommand.Execute(row);
                break;
            case RemoteCommandKind.Remove when QueueRowAt(command.Index, command.Song) is { } row:
                vm.RemoveFromQueueCommand.Execute(row);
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
            case RemoteCommandKind.AddToPlaylist when command.Playlist?.Trim() is { Length: > 0 } playlist
                                                      && FindSong(command.Song) is { } song:
                vm.AddToPlaylist(playlist, song);
                break;
            case RemoteCommandKind.OutputDevice when FindDevice(command.Device) is { } device:
                vm.SelectedOutputDevice = device;
                break;
        }
    }

    // The up-next row at `index`, but only while it is still the song the phone was showing there.
    private SongRow? QueueRowAt(int? index, string? songId) =>
        index is { } i && i >= 0 && i < vm.QueueRows.Count
        && RemoteSongId.FromPath(vm.QueueRows[i].Song.Path) == songId
            ? vm.QueueRows[i]
            : null;

    private Song? FindSong(string? songId) =>
        RemoteSongId.ToPath(songId) is { } path ? vm.FindSong(path) : null;

    private OutputDeviceRow? FindDevice(string? deviceId) =>
        deviceId is null
            ? null
            : vm.OutputDevices.FirstOrDefault(device =>
                string.Equals(device.Id ?? "", deviceId, StringComparison.OrdinalIgnoreCase));
}
