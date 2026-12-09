using System.Reflection;
using System.Runtime.InteropServices;

namespace Kf.Sdk;

[StructLayout(LayoutKind.Sequential)]
internal unsafe struct NativeOpenDuel
{
    public fixed byte Id[40];
    public fixed byte Challenger[1024];
    public fixed byte OpenedAt[40];
}

/// <summary>
/// The native structs of the C ABI. The field order and the types must match
/// <c>kf.sdk/include/kf/sdk/c/kf_sdk_types.h</c> exactly.
/// </summary>
[StructLayout(LayoutKind.Sequential, CharSet = CharSet.Ansi)]
internal unsafe struct NativePosition
{
    public int X;
    public int Y;
}

[StructLayout(LayoutKind.Sequential, CharSet = CharSet.Ansi)]
internal unsafe struct NativeError
{
    public int Code;
    public int HttpStatus;
    public fixed byte Message[256];
}

[StructLayout(LayoutKind.Sequential, CharSet = CharSet.Ansi)]
internal unsafe struct NativeConfig
{
    public fixed byte BaseUrl[256];
    public fixed byte UdpHost[64];
    public int UdpPort;
}

[StructLayout(LayoutKind.Sequential, CharSet = CharSet.Ansi)]
internal unsafe struct NativeSession
{
    public fixed byte Name[64];
    public fixed byte Jwt[2048];
    public fixed byte OtpSeed[64];
    public fixed byte UdpHost[64];
}

[StructLayout(LayoutKind.Sequential, CharSet = CharSet.Ansi)]
internal unsafe struct NativeFighter
{
    public fixed byte Id[64];
    public fixed byte Name[128];
    public NativePosition Position;
    public int Direction;
    public int HitPoints;
    public int MaxHitPoints;
    public int IsAlive;
    public int IsShieldActive;
    public int MainWeapon;
    public int OffhandItem;
    public int ActiveBonusCount;
    public fixed byte ActiveBonuses[8 * 32];
    public int BufferedMovesCount;
}

[StructLayout(LayoutKind.Sequential, CharSet = CharSet.Ansi)]
internal unsafe struct NativeBonus
{
    public fixed byte Id[64];
    public int Type;
    public NativePosition Position;
    public int HitPoints;
    public int IsCollected;
    public int IsDestroyed;
}

[StructLayout(LayoutKind.Sequential, CharSet = CharSet.Ansi)]
internal unsafe struct NativeMatchState
{
    public fixed byte MatchId[64];
    public fixed byte Status[32];
    public fixed byte Winner[64];
    public int TurnNumber;
    public NativePosition BoundsMin;
    public NativePosition BoundsMax;
    public NativeFighter Fighter1;
    public NativeFighter Fighter2;
    public int BonusCount;
    public fixed byte Bonuses[16 * 88];
}

[StructLayout(LayoutKind.Sequential, CharSet = CharSet.Ansi)]
internal unsafe struct NativeEvent
{
    public fixed byte EventType[48];
    public fixed byte Description[256];
    public fixed byte SubjectId[64];
    public int HasPosition;
    public NativePosition Position;
    public int HasValue;
    public int Value;
}

[StructLayout(LayoutKind.Sequential, CharSet = CharSet.Ansi)]
internal unsafe struct NativeFrame
{
    public int HasFrame;
    public fixed byte MatchId[64];
    public int Kind;
    public int TurnNumber;
    public int EventCount;
    public fixed byte Events[32 * 388];
    public NativeMatchState State;
}

[StructLayout(LayoutKind.Sequential, CharSet = CharSet.Ansi)]
internal unsafe struct NativeLobbyPlayer
{
    public fixed byte Name[64];
    public int IsReady;
    public fixed byte Status[32];
    public fixed byte LastActive[32];
    public fixed byte ReadySince[32];
    public fixed byte AvatarUrl[256];
    public fixed byte MatchId[64];
    public fixed byte Opponent[64];
}

[StructLayout(LayoutKind.Sequential, CharSet = CharSet.Ansi)]
internal unsafe struct NativeLobbyStatus
{
    public int WaitingCount;
    public int QueueCount;
    public fixed byte Queue[8 * 64];
    public int PlayerCount;
    public fixed byte Players[16 * 548];
}

[StructLayout(LayoutKind.Sequential, CharSet = CharSet.Ansi)]
internal unsafe struct NativeLobbyJoin
{
    public int Success;
    public fixed byte Message[256];
    public fixed byte MatchId[64];
    public fixed byte Opponent[64];
}

/// <summary>The callbacks the stream calls - on the SDK's own thread.</summary>
[UnmanagedFunctionPointer(CallingConvention.Cdecl)]
internal delegate void FrameCallback(IntPtr frame, IntPtr userData);

[UnmanagedFunctionPointer(CallingConvention.Cdecl)]
internal delegate void ErrorCallback(IntPtr error, IntPtr userData);

/// <summary>
/// The P/Invoke declarations of the C ABI. The library is resolved at runtime
/// by <see cref="NativeLibraryResolver"/>, so the same assembly works on
/// macOS, Linux and Windows.
/// </summary>
internal static class NativeMethods
{
    private const string Library = "kf_sdk_c";

    static NativeMethods()
    {
        NativeLibrary.SetDllImportResolver(typeof(NativeMethods).Assembly, NativeLibraryResolver.Resolve);
    }

    [DllImport(Library, EntryPoint = "kf_sdk_abi_version", CallingConvention = CallingConvention.Cdecl)]
    internal static extern int kf_sdk_abi_version();

    [DllImport(Library, EntryPoint = "kf_sdk_client_create", CallingConvention = CallingConvention.Cdecl)]
    internal static extern IntPtr kf_sdk_client_create(in NativeConfig config, out NativeError error);

    [DllImport(Library, EntryPoint = "kf_sdk_client_destroy", CallingConvention = CallingConvention.Cdecl)]
    internal static extern void kf_sdk_client_destroy(IntPtr client);

    [DllImport(Library, EntryPoint = "kf_sdk_client_create_challenger", CallingConvention = CallingConvention.Cdecl)]
    internal static extern int kf_sdk_client_create_challenger(
        IntPtr client,
        [MarshalAs(UnmanagedType.LPUTF8Str)] string name,
        [MarshalAs(UnmanagedType.LPUTF8Str)] string secret,
        out NativeError error);

    [DllImport(Library, EntryPoint = "kf_sdk_client_login", CallingConvention = CallingConvention.Cdecl)]
    internal static extern int kf_sdk_client_login(
        IntPtr client,
        [MarshalAs(UnmanagedType.LPUTF8Str)] string name,
        [MarshalAs(UnmanagedType.LPUTF8Str)] string secret,
        out NativeSession session,
        out NativeError error);

    [DllImport(Library, EntryPoint = "kf_sdk_client_lobby_join", CallingConvention = CallingConvention.Cdecl)]
    internal static extern int kf_sdk_client_lobby_join(
        IntPtr client, out NativeLobbyJoin join, out NativeError error);

    [DllImport(Library, CallingConvention = CallingConvention.Cdecl)]
    internal static extern int kf_sdk_client_4ffa_join(IntPtr client, int ready, out NativeLobbyJoin join, out NativeError error);

    [DllImport(Library, CallingConvention = CallingConvention.Cdecl)]
    internal static extern int kf_sdk_client_match_roster_json(IntPtr client, [MarshalAs(UnmanagedType.LPUTF8Str)] string id,
        out IntPtr json, out NativeError error);

    [DllImport(Library, CallingConvention = CallingConvention.Cdecl)]
    internal static extern void kf_sdk_match_roster_json_free(IntPtr json);

    [DllImport(Library, CallingConvention = CallingConvention.Cdecl)]
    internal static extern int kf_sdk_client_duel_list(IntPtr client, out IntPtr duels, out nuint count, out NativeError error);
    [DllImport(Library, CallingConvention = CallingConvention.Cdecl)]
    internal static extern void kf_sdk_duel_list_free(IntPtr duels);
    [DllImport(Library, CallingConvention = CallingConvention.Cdecl)]
    internal static extern int kf_sdk_client_duel_open(IntPtr client, out NativeOpenDuel duel, out NativeError error);
    [DllImport(Library, CallingConvention = CallingConvention.Cdecl)]
    internal static extern int kf_sdk_client_duel_join(IntPtr client, [MarshalAs(UnmanagedType.LPUTF8Str)] string id, out NativeLobbyJoin join, out NativeError error);
    [DllImport(Library, CallingConvention = CallingConvention.Cdecl)]
    internal static extern int kf_sdk_client_duel_wait(IntPtr client, [MarshalAs(UnmanagedType.LPUTF8Str)] string id, out NativeLobbyJoin join, out NativeError error);

    [DllImport(Library, EntryPoint = "kf_sdk_client_lobby_status", CallingConvention = CallingConvention.Cdecl)]
    internal static extern int kf_sdk_client_lobby_status(
        IntPtr client, out NativeLobbyStatus status, out NativeError error);

    [DllImport(Library, EntryPoint = "kf_sdk_client_match_state", CallingConvention = CallingConvention.Cdecl)]
    internal static extern int kf_sdk_client_match_state(
        IntPtr client,
        [MarshalAs(UnmanagedType.LPUTF8Str)] string matchId,
        out NativeMatchState state,
        out NativeError error);

    [DllImport(Library, EntryPoint = "kf_sdk_client_open_stream", CallingConvention = CallingConvention.Cdecl)]
    internal static extern int kf_sdk_client_open_stream(
        IntPtr client,
        [MarshalAs(UnmanagedType.LPUTF8Str)] string matchId,
        out IntPtr stream,
        out NativeError error);

    [DllImport(Library, EntryPoint = "kf_sdk_client_send_command", CallingConvention = CallingConvention.Cdecl)]
    internal static extern int kf_sdk_client_send_command(
        IntPtr client, int command, uint seq, out NativeError error);

    [DllImport(Library, EntryPoint = "kf_sdk_client_send_command_as", CallingConvention = CallingConvention.Cdecl)]
    internal static extern int kf_sdk_client_send_command_as(
        IntPtr client,
        [MarshalAs(UnmanagedType.LPUTF8Str)] string name,
        [MarshalAs(UnmanagedType.LPUTF8Str)] string otpSeedOrCode,
        int command,
        uint seq,
        out NativeError error);

    [DllImport(Library, EntryPoint = "kf_sdk_stream_next", CallingConvention = CallingConvention.Cdecl)]
    internal static extern int kf_sdk_stream_next(
        IntPtr stream, int timeoutMs, out NativeFrame frame, out NativeError error);

    [DllImport(Library, EntryPoint = "kf_sdk_stream_open_cb", CallingConvention = CallingConvention.Cdecl)]
    internal static extern int kf_sdk_stream_open_cb(
        IntPtr stream, FrameCallback onFrame, ErrorCallback onError, IntPtr userData);

    [DllImport(Library, EntryPoint = "kf_sdk_stream_close", CallingConvention = CallingConvention.Cdecl)]
    internal static extern void kf_sdk_stream_close(IntPtr stream);

    [DllImport(Library, EntryPoint = "kf_sdk_stream_destroy", CallingConvention = CallingConvention.Cdecl)]
    internal static extern void kf_sdk_stream_destroy(IntPtr stream);

    [DllImport(Library, EntryPoint = "kf_sdk_match_state_to_json", CallingConvention = CallingConvention.Cdecl)]
    internal static extern int kf_sdk_match_state_to_json(
        in NativeMatchState state, byte[] buffer, nuint bufferSize);

    [DllImport(Library, EntryPoint = "kf_sdk_frame_to_json", CallingConvention = CallingConvention.Cdecl)]
    internal static extern int kf_sdk_frame_to_json(
        in NativeFrame frame, byte[] buffer, nuint bufferSize);
}

/// <summary>
/// Finds the shared library: <c>KF_SDK_LIBRARY</c> first, then the platform's
/// own name, then the SDK's build directory.
/// </summary>
internal static class NativeLibraryResolver
{
    internal static IntPtr Resolve(string libraryName, Assembly assembly, DllImportSearchPath? searchPath)
    {
        if (libraryName != "kf_sdk_c")
        {
            return IntPtr.Zero;
        }

        var overridden = Environment.GetEnvironmentVariable("KF_SDK_LIBRARY");
        if (!string.IsNullOrWhiteSpace(overridden) && NativeLibrary.TryLoad(overridden, out var handle))
        {
            return handle;
        }

        var name = OperatingSystem.IsWindows()
            ? "kf_sdk_c.dll"
            : OperatingSystem.IsMacOS()
                ? "libkf_sdk_c.dylib"
                : "libkf_sdk_c.so";

        if (NativeLibrary.TryLoad(name, assembly, searchPath, out handle))
        {
            return handle;
        }

        foreach (var candidate in BuildDirectoryCandidates(name))
        {
            if (NativeLibrary.TryLoad(candidate, out handle))
            {
                return handle;
            }
        }

        throw new DllNotFoundException(
            $"The kf.sdk library ({name}) could not be loaded. Set KF_SDK_LIBRARY to its path.");
    }

    private static IEnumerable<string> BuildDirectoryCandidates(string name)
    {
        var directory = new DirectoryInfo(
            Path.GetDirectoryName(typeof(NativeLibraryResolver).Assembly.Location) ?? ".");

        while (directory is not null)
        {
            foreach (var relative in new[] { "build", Path.Combine("kf.sdk", "build") })
            {
                var candidate = Path.Combine(directory.FullName, relative, name);
                if (File.Exists(candidate))
                {
                    yield return candidate;
                }
            }
            directory = directory.Parent;
        }
    }
}
