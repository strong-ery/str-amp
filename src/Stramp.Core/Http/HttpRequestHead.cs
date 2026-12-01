using System.Collections.Specialized;
using System.Text;
using System.Web;

namespace Stramp.Core.Http;

/// <summary>The request line and headers of one HTTP/1.1 request, for Stramp's small built-in listeners.</summary>
/// <remarks>
/// Read off the connection a byte at a time up to the blank line, so nothing after the head (a
/// WebSocket's first frame) is consumed. A head over 16 KB, a connection that closes early, or a
/// malformed request line reads as null. The path is percent-decoded, a missing query string is an
/// empty collection, and the body is never read.
/// </remarks>
public sealed class HttpRequestHead
{
    private const int MaxHeadBytes = 16 * 1024;

    public required string Method { get; init; }
    public required string Path { get; init; }
    public required NameValueCollection Query { get; init; }
    public required IReadOnlyDictionary<string, string> Headers { get; init; }

    public string? Header(string name) => Headers.TryGetValue(name, out var value) ? value : null;

    public static async Task<HttpRequestHead?> ReadAsync(Stream stream, CancellationToken ct)
    {
        var buffer = new byte[MaxHeadBytes];
        var length = 0;
        while (!EndsWithBlankLine(buffer, length))
        {
            if (length == buffer.Length || await stream.ReadAsync(buffer.AsMemory(length, 1), ct) == 0)
                return null;
            length++;
        }

        return Parse(Encoding.Latin1.GetString(buffer, 0, length - 4));
    }

    private static bool EndsWithBlankLine(byte[] buffer, int length) =>
        length >= 4 && buffer[length - 4] == '\r' && buffer[length - 3] == '\n'
        && buffer[length - 2] == '\r' && buffer[length - 1] == '\n';

    private static HttpRequestHead? Parse(string text)
    {
        var lines = text.Split("\r\n");
        var parts = lines[0].Split(' ');
        if (parts.Length != 3 || !parts[2].StartsWith("HTTP/1.", StringComparison.Ordinal)
            || !parts[1].StartsWith('/'))
            return null;

        var target = parts[1];
        var queryStart = target.IndexOf('?');
        var headers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var line in lines.Skip(1))
        {
            var colon = line.IndexOf(':');
            if (colon > 0)
                headers[line[..colon].Trim()] = line[(colon + 1)..].Trim();
        }

        return new HttpRequestHead
        {
            Method = parts[0],
            Path = Uri.UnescapeDataString(queryStart < 0 ? target : target[..queryStart]),
            Query = HttpUtility.ParseQueryString(queryStart < 0 ? "" : target[(queryStart + 1)..]),
            Headers = headers,
        };
    }
}
