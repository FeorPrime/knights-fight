namespace Kf.Sdk;

/// <summary>The status codes of the ABI - the <c>kf::ErrorCode</c> of the C++ API.</summary>
public enum SdkErrorCode
{
    Ok = 0,
    Transport = 1,
    HttpStatus = 2,
    Crypto = 3,
    Protocol = 4,
    Timeout = 5,
    Conflict = 6,
    Unauthorised = 7,
    NotFound = 8,
    OutOfMemory = 9,
}

/// <summary>
/// A call of the ABI failed. The message is the ABI's own message: it never
/// carries a secret, a seed or a JWT, so it is safe to log.
/// </summary>
public sealed class SdkException : Exception
{
    public SdkErrorCode Code { get; }

    public int HttpStatus { get; }

    /// <summary>The message of the ABI.</summary>
    public string Reason { get; }

    public SdkException(SdkErrorCode code, int httpStatus, string message)
        : base($"[{code}] {message}")
    {
        Code = code;
        HttpStatus = httpStatus;
        Reason = message;
    }
}

internal static class NativeErrorExtensions
{
    internal static unsafe SdkException ToException(this NativeError error)
    {
        var code = Enum.IsDefined(typeof(SdkErrorCode), error.Code)
            ? (SdkErrorCode)error.Code
            : SdkErrorCode.Transport;

        return new SdkException(code, error.HttpStatus, NativeBuffer.Read(error.Message, 256));
    }
}
