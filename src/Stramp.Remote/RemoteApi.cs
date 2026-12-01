using Stramp.Core.Http;

namespace Stramp.Remote;

/// <summary>Answers the remote's plain HTTP endpoints: sources, songs, cover art, playlists and devices.</summary>
/// <remarks>
/// Requests reach it already authenticated. <c>/api/sources</c> lists what can be browsed;
/// <c>/api/songs?source=&amp;q=&amp;offset=&amp;limit=</c> pages through one source, searched when <c>q</c> is
/// set, at most 200 songs at a time; <c>/api/art?song=&amp;size=thumb</c> returns a track's cover, which a
/// phone may cache for a day; <c>/api/playlists?song=</c> lists the playlists and whether each has that
/// song; <c>/api/devices</c> lists the output devices. Anything else is a 404.
/// </remarks>
internal sealed class RemoteApi(IRemotePlayer player)
{
    private const int DefaultPageSize = 100;
    private const int MaxPageSize = 200;

    public async Task ServeAsync(Stream stream, HttpRequestHead head, CancellationToken ct)
    {
        switch (head.Path)
        {
            case "/api/sources":
                await SendJsonAsync(stream, await player.GetSourcesAsync(), ct);
                break;
            case "/api/songs":
                var page = await player.GetSongsAsync(
                    head.Query["source"] ?? "",
                    head.Query["q"] ?? "",
                    Math.Max(0, ParseInt(head.Query["offset"], 0)),
                    Math.Clamp(ParseInt(head.Query["limit"], DefaultPageSize), 1, MaxPageSize));
                await SendJsonAsync(stream, page, ct);
                break;
            case "/api/art":
                await ServeArtAsync(stream, head, ct);
                break;
            case "/api/playlists":
                await SendJsonAsync(stream, await player.GetPlaylistsAsync(head.Query["song"] ?? ""), ct);
                break;
            case "/api/devices":
                await SendJsonAsync(stream, await player.GetDevicesAsync(), ct);
                break;
            default:
                await HttpResponses.SendTextAsync(stream, 404, "Not found", ct);
                break;
        }
    }

    private async Task ServeArtAsync(Stream stream, HttpRequestHead head, CancellationToken ct)
    {
        var size = head.Query["size"] == "thumb" ? RemoteArtSize.Thumbnail : RemoteArtSize.Full;
        var art = head.Query["song"] is { Length: > 0 } id ? await player.GetArtAsync(id, size) : null;
        if (art is null)
            await HttpResponses.SendTextAsync(stream, 404, "No art", ct);
        else
            await HttpResponses.SendAsync(stream, 200, ImageType(art), art, ct, "private, max-age=86400");
    }

    private static Task SendJsonAsync<T>(Stream stream, T value, CancellationToken ct) =>
        HttpResponses.SendAsync(stream, 200, "application/json; charset=utf-8", RemoteJson.Serialize(value), ct);

    private static int ParseInt(string? value, int fallback) =>
        int.TryParse(value, out var parsed) ? parsed : fallback;

    private static string ImageType(byte[] image) => image switch
    {
        [0xFF, 0xD8, ..] => "image/jpeg",
        [0x89, 0x50, 0x4E, 0x47, ..] => "image/png",
        [0x47, 0x49, 0x46, ..] => "image/gif",
        [0x52, 0x49, 0x46, 0x46, _, _, _, _, 0x57, 0x45, 0x42, 0x50, ..] => "image/webp",
        _ => "application/octet-stream",
    };
}
