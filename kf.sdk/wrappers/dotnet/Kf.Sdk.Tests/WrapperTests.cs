using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text.Json;

namespace Kf.Sdk.Tests;

/// <summary>
/// The seven checks of the wrapper test surface. No live server is needed:
/// the suite only talks to a port nothing listens on.
/// </summary>
public class WrapperTests
{
    // The layout of the C header, as the C compiler reports it. A change of
    // the header has to change these numbers, and then this test fails.
    private const int MatchStateSize = 2576;
    private const int FrameSize = 15072;

    private static Config ClosedPortConfig() => new()
    {
        BaseUrl = "http://127.0.0.1:1/api",
        UdpHost = "127.0.0.1",
        UdpPort = 5050,
    };

    [Fact]
    public void The_abi_version_is_at_least_one()
    {
        Assert.True(Client.AbiVersion() >= 1);
    }

    [Fact]
    public void A_client_opens_and_closes()
    {
        using var client = Client.Open(ClosedPortConfig());
        Assert.NotNull(client);
    }

    [Fact]
    public void A_transport_failure_is_a_transport_failure()
    {
        using var client = Client.Open(ClosedPortConfig());

        var failure = Assert.Throws<SdkException>(() => client.Login("bot", "secret"));
        Assert.Equal(SdkErrorCode.Transport, failure.Code);
        Assert.NotEmpty(failure.Reason);
    }

    [Fact]
    public void The_struct_layout_matches_the_abi()
    {
        Assert.Equal(MatchStateSize, Unsafe.SizeOf<NativeMatchState>());
        Assert.Equal(FrameSize, Unsafe.SizeOf<NativeFrame>());

        Assert.Equal(0, OffsetOf<NativeMatchState>(nameof(NativeMatchState.MatchId)));
        Assert.Equal(64, OffsetOf<NativeMatchState>(nameof(NativeMatchState.Status)));
        Assert.Equal(96, OffsetOf<NativeMatchState>(nameof(NativeMatchState.Winner)));
        Assert.Equal(160, OffsetOf<NativeMatchState>(nameof(NativeMatchState.TurnNumber)));
        Assert.Equal(180, OffsetOf<NativeMatchState>(nameof(NativeMatchState.Fighter1)));
        Assert.Equal(672, OffsetOf<NativeMatchState>(nameof(NativeMatchState.Fighter2)));
        Assert.Equal(1164, OffsetOf<NativeMatchState>(nameof(NativeMatchState.BonusCount)));
        Assert.Equal(1168, OffsetOf<NativeMatchState>(nameof(NativeMatchState.Bonuses)));

        Assert.Equal(0, OffsetOf<NativeFrame>(nameof(NativeFrame.HasFrame)));
        Assert.Equal(4, OffsetOf<NativeFrame>(nameof(NativeFrame.MatchId)));
        Assert.Equal(68, OffsetOf<NativeFrame>(nameof(NativeFrame.Kind)));
        Assert.Equal(76, OffsetOf<NativeFrame>(nameof(NativeFrame.EventCount)));
        Assert.Equal(12496, OffsetOf<NativeFrame>(nameof(NativeFrame.State)));
    }

    [Fact]
    public void The_json_escape_hatch_round_trips()
    {
        var state = new MatchState
        {
            MatchId = "match-7",
            Status = "InProgress",
            Winner = "None",
            TurnNumber = 12,
            BoundsMin = new Position(0, 0),
            BoundsMax = new Position(19, 19),
        };

        using var document = JsonDocument.Parse(Client.MatchStateToJson(state));
        var root = document.RootElement;
        Assert.Equal("match-7", root.GetProperty("matchId").GetString());
        Assert.Equal("InProgress", root.GetProperty("status").GetString());
        Assert.Equal("None", root.GetProperty("winner").GetString());
        Assert.Equal(12, root.GetProperty("turnNumber").GetInt32());
        Assert.Equal(19, root.GetProperty("boundsMax").GetProperty("y").GetInt32());

        var frame = new Frame { MatchId = "match-7", Kind = 1, TurnNumber = 12 };
        using var frameDocument = JsonDocument.Parse(Client.FrameToJson(frame));
        Assert.Equal("turn", frameDocument.RootElement.GetProperty("kind").GetString());
        Assert.Equal(12, frameDocument.RootElement.GetProperty("turnNumber").GetInt32());
    }

    [Fact]
    public void The_command_enum_matches()
    {
        Assert.Equal(0, (int)Command.Move);
        Assert.Equal(1, (int)Command.TurnLeft);
        Assert.Equal(2, (int)Command.TurnRight);
        Assert.Equal(3, (int)Command.HitMain);
        Assert.Equal(4, (int)Command.HitOff);
        Assert.Equal(
            new[] { "Move", "TurnLeft", "TurnRight", "HitMain", "HitOff" },
            Enum.GetNames<Command>());
    }

    [Fact]
    public void The_error_mapping_is_complete()
    {
        Assert.Equal(
            new[] { "Ok", "Transport", "HttpStatus", "Crypto", "Protocol", "Timeout", "Conflict", "Unauthorised", "NotFound", "OutOfMemory" },
            Enum.GetNames<SdkErrorCode>());
        Assert.Equal(10, Enum.GetValues<SdkErrorCode>().Length);
    }

    private static int OffsetOf<T>(string field) where T : struct
    {
        return (int)Marshal.OffsetOf<T>(field).ToInt64();
    }
}
