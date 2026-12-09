using System.Net;
using System.Net.Sockets;
using System.Text.Json;
using Kf.Sdk;
using KnightFight.Api.Infrastructure.Services;
using KnightFight.Bot;
using Microsoft.Extensions.DependencyInjection;

namespace KnightFight.Bot.Tests;

public class BotIntegrationTests : IClassFixture<CustomWebApplicationFactory>
{
    private readonly CustomWebApplicationFactory _factory;

    public BotIntegrationTests(CustomWebApplicationFactory factory) => _factory = factory;

    [Fact]
    public async Task FourSdkClientsPlayOneRatedFreeForAll()
    {
        using var http = _factory.CreateClient();
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        var api = new UriBuilder(http.BaseAddress!) { Host = "localhost", Path = "/api" }.Uri.AbsoluteUri;
        var udp = (UdpCommandService)_factory.Services.GetRequiredService<IUdpCommandService>();
        var clients = Enumerable.Range(0, 4).Select(_ => Client.Open(new Config
        {
            BaseUrl = api, UdpHost = "127.0.0.1", UdpPort = udp.BoundPort
        })).ToArray();
        var names = clients.Select(_ => "ffa" + Guid.NewGuid().ToString("N")[..12]).ToArray();
        try
        {
            const string secret = "4ffa-integration-test-secret";
            for (var index = 0; index < clients.Length; index++)
            {
                clients[index].CreateChallenger(names[index], secret);
                clients[index].Login(names[index], secret);
            }

            var assignments = await Task.WhenAll(clients.Select(client => Task.Run(() => client.JoinFreeForAll(), timeout.Token)));
            var id = Assert.Single(assignments.Select(assignment => assignment.MatchId).Distinct());
            Assert.False(string.IsNullOrWhiteSpace(id));
            var state = clients[0].MatchRoster(id);
            Assert.Equal(names.Order(), state.Fighters!.Select(fighter => fighter.Name).Order());
            foreach (var client in clients) client.SendCommand(Command.TurnLeft);
            using var legacy = await http.GetAsync($"/api/match/{id}", timeout.Token);
            Assert.Equal(HttpStatusCode.NotFound, legacy.StatusCode);

            while (state.Status == "InProgress")
            {
                await Task.Delay(100, timeout.Token);
                state = clients[0].MatchRoster(id);
            }
            Assert.Equal("Finished", state.Status);
            Assert.Equal(4, state.Placements!.Count);
            using var replay = JsonDocument.Parse(await http.GetStringAsync($"/api/match/{id}/history?roster=1", timeout.Token));
            var turned = replay.RootElement.EnumerateArray().SelectMany(frame => frame.GetProperty("events").EnumerateArray())
                .Where(evt => evt.GetProperty("eventType").GetString() == "TurnedLeft")
                .Select(evt => evt.GetProperty("subjectId").GetString()).ToHashSet();
            Assert.All(state.Fighters!, fighter => Assert.Contains(fighter.Id, turned));

            foreach (var (ladder, games) in new[] { ("4ffa", 1), ("ranked", 0), ("duels", 0) })
            {
                using var board = JsonDocument.Parse(await http.GetStringAsync($"/api/leaderboard?ladder={ladder}", timeout.Token));
                var rows = board.RootElement.EnumerateArray().Where(row => names.Contains(row.GetProperty("name").GetString())).ToArray();
                Assert.Equal(4, rows.Length);
                Assert.All(rows, row => Assert.Equal(games, row.GetProperty("ratedGames").GetInt32()));
            }
        }
        finally
        {
            foreach (var client in clients) client.Dispose();
        }
    }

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
