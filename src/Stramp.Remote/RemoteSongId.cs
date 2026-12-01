using System.Buffers.Text;
using System.Text;

namespace Stramp.Remote;

/// <summary>Turns a track's file path into the opaque id a phone uses for it, and back.</summary>
/// <remarks>
/// The id is the path's UTF-8 bytes as URL-safe base64, so it survives a query string untouched and is
/// stable across rescans. Decoding something that is not such an id gives null; whether the path names a
/// track the player knows is for the player to check.
/// </remarks>
public static class RemoteSongId
{
    public static string FromPath(string path) => Base64Url.EncodeToString(Encoding.UTF8.GetBytes(path));

    public static string? ToPath(string? id)
    {
        if (string.IsNullOrEmpty(id))
            return null;

        try
        {
            return Encoding.UTF8.GetString(Base64Url.DecodeFromChars(id));
        }
        catch (FormatException)
        {
            // Not an id this class made; the request that carried it finds no song.
            return null;
        }
    }
}
