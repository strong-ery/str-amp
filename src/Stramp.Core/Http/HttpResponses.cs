using System.Text;

namespace Stramp.Core.Http;

/// <summary>Writes complete HTTP/1.1 responses for Stramp's small built-in listeners.</summary>
/// <remarks>
/// Every response carries its full length and closes the connection afterwards; there is no keep-alive.
/// Responses are never sniffed or sent with a referrer, and default to not being cached. The status line's
/// reason phrase comes from the status code.
/// </remarks>
public static class HttpResponses
{
    public static async Task SendAsync(
        Stream stream, int status, string contentType, ReadOnlyMemory<byte> body, CancellationToken ct,
        string cacheControl = "no-cache")
    {
        var head = $"HTTP/1.1 {status} {Reason(status)}\r\n" +
                   $"Content-Type: {contentType}\r\n" +
                   $"Content-Length: {body.Length}\r\n" +
                   $"Cache-Control: {cacheControl}\r\n" +
                   "X-Content-Type-Options: nosniff\r\n" +
                   "Referrer-Policy: no-referrer\r\n" +
                   "Connection: close\r\n\r\n";
        await stream.WriteAsync(Encoding.ASCII.GetBytes(head), ct);
        await stream.WriteAsync(body, ct);
        await stream.FlushAsync(ct);
    }

    public static Task SendTextAsync(Stream stream, int status, string text, CancellationToken ct) =>
        SendAsync(stream, status, "text/plain; charset=utf-8", Encoding.UTF8.GetBytes(text), ct);

    private static string Reason(int status) => status switch
    {
        200 => "OK",
        400 => "Bad Request",
        401 => "Unauthorized",
        404 => "Not Found",
        405 => "Method Not Allowed",
        503 => "Service Unavailable",
        _ => "Error",
    };
}
