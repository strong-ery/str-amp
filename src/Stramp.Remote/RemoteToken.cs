using System.Buffers.Text;
using System.Security.Cryptography;
using System.Text;

namespace Stramp.Remote;

/// <summary>The secret a phone presents to prove it was paired.</summary>
/// <remarks>
/// A token is 128 random bits written as URL-safe base64, so it fits in a link or QR code as-is.
/// Comparison takes the same time however much of a guess matches.
/// </remarks>
public static class RemoteToken
{
    public static string Create() => Base64Url.EncodeToString(RandomNumberGenerator.GetBytes(16));

    public static bool Matches(string expected, string? presented) =>
        presented is not null && CryptographicOperations.FixedTimeEquals(
            Encoding.UTF8.GetBytes(expected), Encoding.UTF8.GetBytes(presented));
}
