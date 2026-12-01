using System.Collections.Concurrent;
using System.Reflection;
using Stramp.Core.Http;

namespace Stramp.Remote;

/// <summary>Serves the phone web app that is embedded in this assembly.</summary>
/// <remarks>
/// The files come from str-amp_mobile's <c>web</c> folder at build time and are embedded under
/// <c>web/</c>. Nothing is read from disk at run time, so a request path can never reach outside the
/// app. <c>/</c> is <c>index.html</c>; a build without the app answers it with a page that says so.
/// Files are read once and kept, and are served with no-cache so a phone picks up a new Stramp's app.
/// </remarks>
internal static class RemoteWebAssets
{
    private const string Prefix = "web/";

    private static readonly Assembly Assembly = typeof(RemoteWebAssets).Assembly;
    private static readonly Lazy<Dictionary<string, string>> Resources = new(FindResources);
    private static readonly ConcurrentDictionary<string, byte[]> Loaded = new(StringComparer.Ordinal);

    public static Task ServeAsync(Stream stream, string path, CancellationToken ct)
    {
        var name = path == "/" ? "index.html" : path.TrimStart('/');
        if (!Resources.Value.TryGetValue(name, out var resource))
        {
            return name == "index.html"
                ? HttpResponses.SendTextAsync(stream, 503,
                    "This build of Stramp was made without the phone remote's web app (str-amp_mobile).", ct)
                : HttpResponses.SendTextAsync(stream, 404, "Not found", ct);
        }

        var bytes = Loaded.GetOrAdd(resource, Read);
        return HttpResponses.SendAsync(stream, 200, ContentType(name), bytes, ct);
    }

    private static Dictionary<string, string> FindResources()
    {
        var resources = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var resource in Assembly.GetManifestResourceNames())
        {
            if (resource.StartsWith(Prefix, StringComparison.Ordinal))
                resources[resource[Prefix.Length..].Replace('\\', '/')] = resource;
        }

        return resources;
    }

    private static byte[] Read(string resource)
    {
        using var source = Assembly.GetManifestResourceStream(resource)!;
        using var copy = new MemoryStream();
        source.CopyTo(copy);
        return copy.ToArray();
    }

    private static string ContentType(string name) => Path.GetExtension(name).ToLowerInvariant() switch
    {
        ".html" => "text/html; charset=utf-8",
        ".js" => "text/javascript; charset=utf-8",
        ".css" => "text/css; charset=utf-8",
        ".json" => "application/json; charset=utf-8",
        ".webmanifest" => "application/manifest+json; charset=utf-8",
        ".svg" => "image/svg+xml",
        ".png" => "image/png",
        ".ico" => "image/x-icon",
        ".woff2" => "font/woff2",
        _ => "application/octet-stream",
    };
}
