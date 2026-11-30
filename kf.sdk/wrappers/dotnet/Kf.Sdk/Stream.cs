namespace Kf.Sdk;

/// <summary>
/// The event stream of a match. Both ways of reading it are always available:
/// <see cref="Next"/> polls, and <see cref="OpenCallback"/> delivers the frames
/// on the SDK's own thread.
/// </summary>
public sealed class Stream : IDisposable
{
    private IntPtr _handle;
    private bool _disposed;
    private FrameCallback? _frameCallback;
    private ErrorCallback? _errorCallback;

    internal Stream(IntPtr handle)
    {
        _handle = handle;
    }

    private IntPtr Handle
    {
        get
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            return _handle;
        }
    }

    /// <summary>
    /// Wait for one frame. <c>null</c> means the wait expired without a frame;
    /// a failure throws.
    /// </summary>
    public Frame? Next(int timeoutMs = 1000)
    {
        var status = NativeMethods.kf_sdk_stream_next(Handle, timeoutMs, out var frame, out var error);
        if (status != 0)
        {
            throw error.ToException();
        }
        return frame.HasFrame != 0 ? Frame.FromNative(frame) : null;
    }

    /// <summary>
    /// Deliver the frames through a callback. The callback runs on the SDK's
    /// own thread, so it must not block.
    /// </summary>
    public unsafe void OpenCallback(Action<Frame> onFrame, Action<SdkException>? onError = null)
    {
        ArgumentNullException.ThrowIfNull(onFrame);

        void FrameBridge(IntPtr framePointer, IntPtr _)
        {
            try
            {
                var frame = Frame.FromNative(*(NativeFrame*)framePointer);
                onFrame(frame);
            }
            catch
            {
                // An exception must never unwind into the C frame.
            }
        }

        void ErrorBridge(IntPtr errorPointer, IntPtr _)
        {
            if (onError is null)
            {
                return;
            }
            try
            {
                var error = *(NativeError*)errorPointer;
                onError(error.ToException());
            }
            catch
            {
                // An exception must never unwind into the C frame.
            }
        }

        _frameCallback = new FrameCallback(FrameBridge);
        _errorCallback = new ErrorCallback(ErrorBridge);

        var status = NativeMethods.kf_sdk_stream_open_cb(
            Handle, _frameCallback, _errorCallback, IntPtr.Zero);
        if (status != 0)
        {
            throw new SdkException(SdkErrorCode.Protocol, 0, "The callback could not be registered.");
        }
    }

    /// <summary>Stop the delivery of frames.</summary>
    public void Close()
    {
        if (!_disposed && _handle != IntPtr.Zero)
        {
            NativeMethods.kf_sdk_stream_close(_handle);
        }
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }
        _disposed = true;
        if (_handle != IntPtr.Zero)
        {
            NativeMethods.kf_sdk_stream_destroy(_handle);
            _handle = IntPtr.Zero;
        }
        _frameCallback = null;
        _errorCallback = null;
    }
}
