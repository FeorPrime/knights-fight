using System.Runtime.InteropServices;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Kf.Sdk;

/// <summary>
/// A client of the API. The client keeps the session - the name, the bearer
/// token and the OTP seed - so the commands do not repeat the credentials.
/// </summary>
public sealed class Client : IDisposable
{
    private static readonly JsonSerializerOptions RosterJson = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() }
    };

    public LobbyJoin JoinFreeForAll(bool ready = true)
    {
        if (NativeMethods.kf_sdk_client_4ffa_join(Handle, ready ? 1 : 0, out var join, out var error) != 0)
            throw error.ToException();
        return Kf.Sdk.LobbyJoin.FromNative(join);
    }

    public MatchState MatchRoster(string id)
    {
        if (NativeMethods.kf_sdk_client_match_roster_json(Handle, id, out var pointer, out var error) != 0)
            throw error.ToException();
        try
        {
            return JsonSerializer.Deserialize<MatchState>(Marshal.PtrToStringUTF8(pointer)!, RosterJson)
                ?? throw new JsonException("Match state is missing.");
        }
        finally { NativeMethods.kf_sdk_match_roster_json_free(pointer); }
    }
    private IntPtr _handle;
    private bool _disposed;

    private Client(IntPtr handle)
    {
        _handle = handle;
    }

    /// <summary>
    /// Open a client. It touches no network, so it never fails because the
    /// server is down.
    /// </summary>
    public static Client Open(Config config)
    {
        ArgumentNullException.ThrowIfNull(config);

        var native = config.ToNative();
        var handle = NativeMethods.kf_sdk_client_create(in native, out var error);
        if (handle == IntPtr.Zero)
        {
            throw error.ToException();
        }
        return new Client(handle);
    }

    /// <summary>The revision of the ABI this wrapper was written against.</summary>
    public static int AbiVersion() => NativeMethods.kf_sdk_abi_version();

    private IntPtr Handle
    {
        get
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            return _handle;
        }
    }

    /// <summary>Register a challenger.</summary>
    public void CreateChallenger(string name, string secret)
    {
        var status = NativeMethods.kf_sdk_client_create_challenger(
            Handle, name, secret, out var error);
        if (status != 0)
        {
            throw error.ToException();
        }
    }

    /// <summary>Log in and keep the session.</summary>
    public Session Login(string name, string secret)
    {
        var status = NativeMethods.kf_sdk_client_login(
            Handle, name, secret, out var session, out var error);
        if (status != 0)
        {
            throw error.ToException();
        }
        return Session.FromNative(session);
    }

    /// <summary>Mark the challenger ready and wait for an opponent - a long poll.</summary>
    public LobbyJoin LobbyJoin()
    {
        var status = NativeMethods.kf_sdk_client_lobby_join(Handle, out var join, out var error);
        if (status != 0)
        {
            throw error.ToException();
        }
        return Kf.Sdk.LobbyJoin.FromNative(join);
    }

    public unsafe OpenDuel[] ListDuels()
    {
        var status = NativeMethods.kf_sdk_client_duel_list(Handle, out var pointer, out var count, out var error);
        if (status != 0) throw error.ToException();
        try
        {
            var entries = new OpenDuel[checked((int)count)];
            for (var index = 0; index < entries.Length; index++)
                entries[index] = Kf.Sdk.OpenDuel.FromNative(((NativeOpenDuel*)pointer)[index]);
            return entries;
        }
        finally { NativeMethods.kf_sdk_duel_list_free(pointer); }
    }

    public OpenDuel OpenDuel()
    {
        var status = NativeMethods.kf_sdk_client_duel_open(Handle, out var duel, out var error);
        if (status != 0) throw error.ToException();
        return Kf.Sdk.OpenDuel.FromNative(duel);
    }

    public LobbyJoin JoinDuel(string id) => EnterDuel(id, wait: false);
    public LobbyJoin WaitForDuel(string id) => EnterDuel(id, wait: true);

    private LobbyJoin EnterDuel(string id, bool wait)
    {
        var status = wait
            ? NativeMethods.kf_sdk_client_duel_wait(Handle, id, out var join, out var error)
            : NativeMethods.kf_sdk_client_duel_join(Handle, id, out join, out error);
        if (status != 0) throw error.ToException();
        return Kf.Sdk.LobbyJoin.FromNative(join);
    }

    /// <summary>Read the lobby.</summary>
    public LobbyStatus LobbyStatus()
    {
        var status = NativeMethods.kf_sdk_client_lobby_status(Handle, out var lobby, out var error);
        if (status != 0)
        {
            throw error.ToException();
        }
        return Kf.Sdk.LobbyStatus.FromNative(lobby);
    }

    /// <summary>Read the state of a match.</summary>
    public MatchState MatchState(string matchId)
    {
        var status = NativeMethods.kf_sdk_client_match_state(
            Handle, matchId, out var state, out var error);
        if (status != 0)
        {
            throw error.ToException();
        }
        return Kf.Sdk.MatchState.FromNative(state);
    }

    /// <summary>Open the event stream of a match.</summary>
    public Stream OpenStream(string matchId)
    {
        var status = NativeMethods.kf_sdk_client_open_stream(
            Handle, matchId, out var stream, out var error);
        if (status != 0)
        {
            throw error.ToException();
        }
        return new Stream(stream);
    }

    /// <summary>Send a command with the session of the client.</summary>
    public void SendCommand(Command command, uint seq = 1)
    {
        var status = NativeMethods.kf_sdk_client_send_command(Handle, (int)command, seq, out var error);
        if (status != 0)
        {
            throw error.ToException();
        }
    }

    /// <summary>Send a command with explicit credentials.</summary>
    public void SendCommandAs(string name, string otpSeedOrCode, Command command, uint seq = 1)
    {
        var status = NativeMethods.kf_sdk_client_send_command_as(
            Handle, name, otpSeedOrCode, (int)command, seq, out var error);
        if (status != 0)
        {
            throw error.ToException();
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
            NativeMethods.kf_sdk_client_destroy(_handle);
            _handle = IntPtr.Zero;
        }
    }

    /// <summary>
    /// The state as JSON - the escape hatch for what the structs do not carry.
    /// </summary>
    public static unsafe string MatchStateToJson(MatchState state)
    {
        ArgumentNullException.ThrowIfNull(state);

        var native = state.ToNative();
        var buffer = new byte[4096];
        var written = NativeMethods.kf_sdk_match_state_to_json(in native, buffer, (nuint)buffer.Length);
        if (written <= 0)
        {
            throw new SdkException(SdkErrorCode.Protocol, 0, "The state did not fit into the buffer.");
        }
        return System.Text.Encoding.UTF8.GetString(buffer, 0, written);
    }

    /// <summary>The frame as JSON.</summary>
    public static unsafe string FrameToJson(Frame frame)
    {
        ArgumentNullException.ThrowIfNull(frame);

        var native = frame.ToNative();
        var buffer = new byte[4096];
        var written = NativeMethods.kf_sdk_frame_to_json(in native, buffer, (nuint)buffer.Length);
        if (written <= 0)
        {
            throw new SdkException(SdkErrorCode.Protocol, 0, "The frame did not fit into the buffer.");
        }
        return System.Text.Encoding.UTF8.GetString(buffer, 0, written);
    }
}
