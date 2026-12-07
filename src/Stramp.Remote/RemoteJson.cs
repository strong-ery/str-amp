using System.Text.Json;
using System.Text.Json.Serialization;

namespace Stramp.Remote;

/// <summary>The JSON shape of everything the remote sends and receives.</summary>
/// <remarks>
/// Property names and enum values are camelCase. Pushed messages are an object whose <c>type</c> says
/// which they are (<c>state</c>, <c>upNext</c> or <c>lyrics</c>); a command that does not parse, or names a command
/// that does not exist, reads as null and is ignored.
/// </remarks>
internal static class RemoteJson
{
    public static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase, allowIntegerValues: false) },
    };

    public static byte[] Serialize<T>(T value) => JsonSerializer.SerializeToUtf8Bytes(value, Options);

    public static byte[] StateMessage(RemoteState state) =>
        Serialize(new { type = "state", state });

    public static byte[] UpNextMessage(IReadOnlyList<RemoteQueueEntry> items) =>
        Serialize(new { type = "upNext", items });

    public static byte[] LyricsMessage(RemoteLyrics lyrics) =>
        Serialize(new { type = "lyrics", lyrics });

    public static RemoteCommand? ReadCommand(ReadOnlySpan<byte> json)
    {
        try
        {
            return JsonSerializer.Deserialize<RemoteCommand>(json, Options);
        }
        catch (JsonException)
        {
            // A malformed command from a phone; only that one command is dropped.
            return null;
        }
    }
}
