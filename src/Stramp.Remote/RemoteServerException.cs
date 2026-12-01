namespace Stramp.Remote;

/// <summary>The phone remote's server could not start.</summary>
/// <remarks>The message is written for the user and can be shown as it is.</remarks>
public sealed class RemoteServerException(string message, Exception? inner = null) : Exception(message, inner);
