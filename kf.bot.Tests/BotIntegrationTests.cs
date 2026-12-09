using System.Net;
using System.Net.Sockets;
using System.Text.Json;
using Kf.Sdk;
using KnightFight.Bot;

namespace KnightFight.Bot.Tests;

public class BotIntegrationTests : IClassFixture<CustomWebApplicationFactory>
{
    private readonly CustomWebApplicationFactory _factory;

    public BotIntegrationTests(CustomWebApplicationFactory factory) => _factory = factory;

    [Fact]
    public async Task SdkListsAndPlaysAnUnrankedDuel()
    {
        using var http = _factory.CreateClient();
        var api = new UriBuilder(http.BaseAddress!) { Host = "localhost", Path = "/api" }.Uri.AbsoluteUri;
        using var host = Client.Open(new Config { BaseUrl = api });
        using var guest = Client.Open(new Config { BaseUrl = api });
        using var reader = Client.Open(new Config { BaseUrl = api });
        const string secret = "duel-integration-test-secret";
        var hostName = "host" + Guid.NewGuid().ToString("N")[..12];
        var guestName = "guest" + Guid.NewGuid().ToString("N")[..12];
        host.CreateChallenger(hostName, secret);
        guest.CreateChallenger(guestName, secret);
        host.Login(hostName, secret);
        guest.Login(guestName, secret);

        var duel = host.OpenDuel();
        Assert.Equal(hostName, duel.Challenger);
        Assert.Contains(duel, reader.ListDuels());
        Assert.Equal(408, Assert.Throws<SdkException>(() => host.WaitForDuel(duel.Id)).HttpStatus);
        var guestMatch = guest.JoinDuel(duel.Id);
        var hostMatch = host.WaitForDuel(duel.Id);
        Assert.Equal(guestMatch.MatchId, hostMatch.MatchId);
        Assert.Equal(guestName, hostMatch.Opponent);
        Assert.Equal(hostName, guestMatch.Opponent);
        Assert.DoesNotContain(duel, reader.ListDuels());

        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        var state = host.MatchState(hostMatch.MatchId);
        while (BotStrategy.IsInProgress(state))
        {
            await Task.Delay(100, timeout.Token);
            state = host.MatchState(hostMatch.MatchId);
        }
        using var summary = JsonDocument.Parse(await http.GetStringAsync($"/api/match/{hostMatch.MatchId}"));
        Assert.True(summary.RootElement.GetProperty("isUnranked").GetBoolean());
        Assert.Equal("Finished", summary.RootElement.GetProperty("status").GetString());
    }

    [Fact]
    public async Task BotRegistersAndSdkUsesSeparateUdpHost()
    {
        using var http = _factory.CreateClient();
        var api = new UriBuilder(http.BaseAddress!) { Host = "localhost", Path = "/api/" }.Uri.AbsoluteUri;
        using var udp = new UdpClient(new IPEndPoint(IPAddress.Loopback, 0));
        var port = ((IPEndPoint)udp.Client.LocalEndPoint!).Port;
        var path = Path.Combine(Path.GetTempPath(), $"kf-bot-{Guid.NewGuid():N}.json");
        var name = "bot" + Guid.NewGuid().ToString("N")[..12];

        try
        {
            Assert.Equal(0, await BotProgram.RunAsync(
                ["create", path, name, "--api", api, "--udp-host", "127.0.0.1", "--udp-port", port.ToString()]));
            using var config = JsonDocument.Parse(await File.ReadAllTextAsync(path));
            var root = config.RootElement;
            Assert.Equal("adaptive", root.GetProperty("strategy").GetString());
            Assert.Equal("127.0.0.1", root.GetProperty("udpHost").GetString());
            Assert.Equal(port, root.GetProperty("udpPort").GetInt32());
            var baseUrl = root.GetProperty("apiUrl").GetString()!.TrimEnd('/');
            var secret = root.GetProperty("secret").GetString()!;
            using var client = Client.Open(new Config
            {
                BaseUrl = baseUrl,
                UdpHost = root.GetProperty("udpHost").GetString()!,
                UdpPort = root.GetProperty("udpPort").GetInt32()
            });
            var login = client.Login(name, secret);
            Assert.NotEmpty(login.Jwt);
            Assert.Equal("127.0.0.1", login.UdpHost);
            Assert.Contains(client.LobbyStatus().Players, player => player.Name == name);
            var timeout = Assert.Throws<SdkException>(() => client.LobbyJoin());
            Assert.Equal(408, timeout.HttpStatus);
            using var opponent = Client.Open(new Config { BaseUrl = baseUrl });
            var opponentName = "bot" + Guid.NewGuid().ToString("N")[..12];
            const string opponentSecret = "opponent-test-secret";
            opponent.CreateChallenger(opponentName, opponentSecret);
            opponent.Login(opponentName, opponentSecret);
            var matchId = opponent.LobbyJoin().MatchId;
            Assert.NotEmpty(matchId);
            var conflict = Assert.Throws<SdkException>(() => client.LobbyJoin());
            Assert.Equal(SdkErrorCode.Conflict, conflict.Code);
            Assert.Contains(client.LobbyStatus().Players, player => player.Name == name && player.MatchId == matchId);
            var state = client.MatchState(matchId);
            Assert.Equal(matchId, state.MatchId);
            Assert.True(BotStrategy.IsInProgress(state));
            client.SendCommand(Command.Move, 42);
            using var wait = new CancellationTokenSource(TimeSpan.FromSeconds(5));
            using var packet = JsonDocument.Parse((await udp.ReceiveAsync(wait.Token)).Buffer);
            Assert.Equal(name, packet.RootElement.GetProperty("n").GetString());
            Assert.Equal(42, packet.RootElement.GetProperty("seq").GetInt32());
        }
        finally
        {
            File.Delete(path);
        }
    }
}
