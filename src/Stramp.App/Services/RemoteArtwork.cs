using Avalonia.Media.Imaging;
using Stramp.Core.Library;
using Stramp.Remote;

namespace Stramp.App.Services;

/// <summary>Cover art for the phone remote: originals for now playing, small thumbnails for lists.</summary>
/// <remarks>
/// Thumbnails are decoded to 160 px wide and re-encoded as JPEG, so a page of a hundred songs costs about
/// a megabyte rather than a hundred full-size covers; the last 400 are kept, and only the last few
/// originals. At most four covers are read at once however many a phone asks for. A track without art
/// gives null, and so does a thumbnail of art that will not decode.
/// </remarks>
internal sealed class RemoteArtwork
{
    private const int ThumbnailWidth = 160;
    private const int ThumbnailQuality = 82;
    private const int ConcurrentReads = 4;

    private readonly ArtCache _thumbnails = new(maxSize: 400);
    private readonly ArtCache _originals = new(maxSize: 4);
    private readonly SemaphoreSlim _slots = new(ConcurrentReads);

    public async Task<byte[]?> GetAsync(string path, RemoteArtSize size)
    {
        var cache = size == RemoteArtSize.Thumbnail ? _thumbnails : _originals;
        if (cache.TryGet(path, out var cached))
            return cached;

        await _slots.WaitAsync();
        try
        {
            if (cache.TryGet(path, out cached))
                return cached;

            var art = ArtCache.ReadEmbeddedArt(path);
            if (art is not null && size == RemoteArtSize.Thumbnail)
                art = Shrink(art);
            cache.Put(path, art);
            return art;
        }
        finally
        {
            _slots.Release();
        }
    }

    private static byte[]? Shrink(byte[] art)
    {
        try
        {
            using var input = new MemoryStream(art);
            using var bitmap = Bitmap.DecodeToWidth(input, ThumbnailWidth, BitmapInterpolationMode.HighQuality);
            using var output = new MemoryStream();
            bitmap.Save(output, new JpegBitmapEncoderOptions { Quality = ThumbnailQuality });
            return output.ToArray();
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or NotSupportedException)
        {
            // Embedded art the decoder rejects; the phone shows its placeholder instead.
            return null;
        }
    }
}
