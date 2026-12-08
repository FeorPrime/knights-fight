using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text.Json;
using KnightFight.Api.Infrastructure;
using KnightFight.Api.Infrastructure.Services;
using KnightFight.Api.Infrastructure.Services.Crypto;
using KnightFight.Api.Models.Requests;
using KnightFight.Api.Models.Entities;
using KnightFight.Api.Models.Mappers;
using KnightFight.Api.Models.Responses;
using KnightFight.Game.Management;
using KnightFight.Game.Engine;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace KnightFight.Api.Tests;

public class CustomWebApplicationFactory : WebApplicationFactory<Program>
{
    private readonly string _dbName = Guid.NewGuid().ToString();

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.ConfigureAppConfiguration(config =>
        {
            // Bind the UDP listener to an ephemeral port. The service claims its port while
            // starting up and lets a refused bind fail the app, so a test host that kept the
            // documented 5050 would fight a locally running API and every Fact here would fail.
            config.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["UdpSettings:Port"] = "0",

                // The lobby holds a ready request until an opponent shows up. A test that
                // readies a lone challenger would otherwise block for the full minute.
                ["Lobby:WaitSeconds"] = "1",
                ["Lobby:PollIntervalMs"] = "25",
            });
        });

        builder.ConfigureServices(services =>
        {
            var descriptors = services.Where(d =>
                d.ServiceType == typeof(DbContextOptions<KfContext>) ||
                d.ServiceType == typeof(IDbContextFactory<KfContext>) ||
                d.ServiceType == typeof(KfContext) ||
                d.ServiceType.Namespace?.StartsWith("Microsoft.EntityFrameworkCore") == true ||
                d.ServiceType.Namespace?.StartsWith("Npgsql.EntityFrameworkCore") == true).ToList();

            foreach (var d in descriptors)
            {
                services.Remove(d);
            }

            services.AddDbContextFactory<KfContext>(options =>
            {
                options.UseInMemoryDatabase(_dbName);
            });
        });
    }

    public async Task SeedDatabaseAsync(Action<KfContext> seedAction)
    {
        using var scope = Services.CreateScope();
        var factory = scope.ServiceProvider.GetRequiredService<IDbContextFactory<KfContext>>();
        await using var ctx = await factory.CreateDbContextAsync();
        seedAction(ctx);
        await ctx.SaveChangesAsync();
    }
}

public class EndpointContractTests : IClassFixture<CustomWebApplicationFactory>
{
    private readonly CustomWebApplicationFactory _factory;
    private readonly HttpClient _client;
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true
    };

    public EndpointContractTests(CustomWebApplicationFactory factory)
    {
        _factory = factory;
        _client = factory.CreateClient();
    }

    [Fact]
    public async Task PublicKey_ReturnsTheServerKeyAsResult()
    {
        var response = await _client.GetAsync("/api/auth/public-key");
        response.EnsureSuccessStatusCode();

        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.True(body.TryGetProperty("result", out var result), "the response carries a 'result' field");
        var pem = result.GetString();
        Assert.NotNull(pem);
        Assert.StartsWith("-----BEGIN PUBLIC KEY-----", pem);
    }

    [Theory]
    [InlineData("", "127.0.0.1")]
    [InlineData("192.0.2.42", "192.0.2.42")]
    public async Task Login_ReturnsTheAdvertisedIpOrResolvesTheApiHost(string advertisedHost, string expectedIp)
    {
        using var factory = _factory.WithWebHostBuilder(builder => builder.ConfigureAppConfiguration(config =>
            config.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["UdpSettings:AdvertisedHost"] = advertisedHost
            })));
        using var client = factory.CreateClient();
        client.DefaultRequestHeaders.Host = "localhost:5000";

        var name = $"Login-{Guid.NewGuid():N}";
        const string secret = "test-login-secret";
        var hash = await CryptoService.GetHash(secret);
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var dbFactory = scope.ServiceProvider.GetRequiredService<IDbContextFactory<KfContext>>();
            await using var db = await dbFactory.CreateDbContextAsync();
            db.Challengers.Add(new ChallengerModel { ChallengerName = name, Secret = hash });
            await db.SaveChangesAsync();
        }

        using var serverKey = RSA.Create();
        serverKey.ImportFromPem(await CryptoService.GetPublicKeyPem());
        using var clientKey = RSA.Create();
        var credentials = JsonSerializer.SerializeToUtf8Bytes(new AuthTokenRequest(name, secret));
        var request = new EncryptedRequest
        {
            Payload = Convert.ToBase64String(serverKey.Encrypt(credentials, RSAEncryptionPadding.OaepSHA256)),
            OpenPayload = clientKey.ExportSubjectPublicKeyInfoPem()
        };
        using var response = await client.PostAsJsonAsync("/api/auth/login", request);
        response.EnsureSuccessStatusCode();

        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        var result = body.GetProperty("resultValue");
        Assert.Equal(expectedIp, result.GetProperty("udp_host").GetString());
        Assert.NotEmpty(result.GetProperty("encryptedKey").GetString()!);
        Assert.NotEmpty(result.GetProperty("ciphertext").GetString()!);
    }

    [Fact]
    public async Task GetChallengers_ReturnsExpectedShapeAndPagination()
    {
        await _factory.SeedDatabaseAsync(ctx =>
        {
            if (!ctx.Challengers.Any(c => c.ChallengerName == "KnightAlpha"))
            {
                ctx.Challengers.Add(new ChallengerModel
                {
                    ChallengerName = "KnightAlpha",
                    Secret = "hash1",
                    Wins = 5,
                    Loses = 2,
                    Draws = 1,
                    Challenges = 8
                });
                ctx.Challengers.Add(new ChallengerModel
                {
                    ChallengerName = "KnightBeta",
                    Secret = "hash2",
                    Wins = 10,
                    Loses = 1,
                    Draws = 0,
                    Challenges = 11
                });
            }
        });

        // Test snake_case query param
        var response = await _client.GetAsync("/api/challenger?page=0&page_size=5");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var content = await response.Content.ReadFromJsonAsync<PagedChallengersResponse>(JsonOptions);
        Assert.NotNull(content);
        Assert.NotNull(content.Items);
        Assert.True(content.TotalCount >= 2);
        Assert.Equal(0, content.Page);
        Assert.Equal(5, content.PageSize);

        var firstItem = content.Items[0];
        Assert.True(firstItem.Id > 0);
        Assert.False(string.IsNullOrEmpty(firstItem.Name));
        Assert.NotEqual(default, firstItem.RegisteredAt);
    }

    [Fact]
    public async Task GetLeaderboard_ReturnsRankedChallengers()
    {
        await _factory.SeedDatabaseAsync(ctx =>
        {
            if (!ctx.Challengers.Any(c => c.ChallengerName == "Leader1"))
            {
                ctx.Challengers.Add(new ChallengerModel
                {
                    ChallengerName = "Leader1",
                    Secret = "h1",
                    Wins = 10,
                    Loses = 2,
                    Draws = 1 // Score = 31
                });
                ctx.Challengers.Add(new ChallengerModel
                {
                    ChallengerName = "Leader2",
                    Secret = "h2",
                    Wins = 5,
                    Loses = 5,
                    Draws = 0 // Score = 15
                });
            }
        });

        var response = await _client.GetAsync("/api/leaderboard?limit=10&sort=points");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var items = await response.Content.ReadFromJsonAsync<List<RankedChallengerResponse>>(JsonOptions);
        Assert.NotNull(items);
        Assert.NotEmpty(items);

        // Check ranking and scores are ordered descending
        for (int i = 0; i < items.Count; i++)
        {
            Assert.Equal(items[i].Games == 0 ? (int?)null : i + 1, items[i].Rank);
            if (i > 0)
            {
                Assert.True(items[i - 1].Score >= items[i].Score);
            }
        }
    }

    [Fact]
    public async Task GetChallengerStats_ReportsResultsAndEquipmentFromTheChallengersSlot()
    {
        await using var factory = new CustomWebApplicationFactory();
        using var client = factory.CreateClient();
        var now = DateTime.UtcNow;
        await factory.SeedDatabaseAsync(db =>
        {
            db.Challengers.AddRange(
                new ChallengerModel { Id = 10, ChallengerName = "Player", Secret = "hash" },
                new ChallengerModel { Id = 11, ChallengerName = "First", Secret = "hash" },
                new ChallengerModel { Id = 12, ChallengerName = "Second", Secret = "hash" },
                new ChallengerModel { Id = 13, ChallengerName = "New", Secret = "hash" });

            void AddMatch(int playerSlot, long opponentId, string opponentName, int? outcome, int minutesAgo)
            {
                var matchId = Guid.NewGuid();
                db.Matches.Add(new PersistedMatch
                {
                    Id = matchId, StartedAt = now.AddMinutes(-minutesAgo),
                    Lifecycle = outcome.HasValue ? MatchLifecycle.Finished : MatchLifecycle.Interrupted
                });
                db.MatchParticipants.AddRange(
                    new MatchParticipant
                    {
                        MatchId = matchId, Slot = playerSlot, ChallengerId = 10, FighterId = "Player", DisplayName = "Player"
                    },
                    new MatchParticipant
                    {
                        MatchId = matchId, Slot = 3 - playerSlot, ChallengerId = opponentId,
                        FighterId = opponentName, DisplayName = opponentName
                    });
                if (outcome is not int winner)
                    return;

                db.MatchResults.Add(new MatchResult { MatchId = matchId, TerminalTurnNumber = 1, Outcome = winner });
                db.MatchTurns.Add(new MatchTurn { MatchId = matchId, TurnNumber = 1, PayloadVersion = 1, PayloadJson = "{}" });
                db.MatchItemUses.AddRange(
                    new MatchItemUse { MatchId = matchId, FighterSlot = playerSlot, Category = MatchItemCategory.Weapon, ItemName = "Sword" },
                    new MatchItemUse { MatchId = matchId, FighterSlot = playerSlot, Category = MatchItemCategory.Bonus, ItemName = "Haste" },
                    new MatchItemUse { MatchId = matchId, FighterSlot = 3 - playerSlot, Category = MatchItemCategory.Weapon, ItemName = "Axe" });
            }

            AddMatch(2, 11, "First", 2, 4);
            AddMatch(1, 12, "Second", 2, 3);
            AddMatch(1, 11, "First", 0, 2);
            AddMatch(2, 12, "Second", null, 1);
            AddMatch(1, 11, "First", 1, 15 * 24 * 60);
        });

        var stats = Assert.IsType<ChallengerStatsResponse>(
            await client.GetFromJsonAsync<ChallengerStatsResponse>("/api/challenger/10/stats?page=99", JsonOptions));
        Assert.Equal((2, 1, 1), (stats.Wins, stats.Losses, stats.Draws));
        Assert.Equal(0, stats.Page);
        Assert.Equal(5, stats.TotalMatches);
        Assert.Equal(new[] { "Interrupted", "Draw", "Loss", "Win", "Win" }, stats.Matches.Select(m => m.Result));
        Assert.Equal(new ChallengerOpponentDto(11, "First", 2, 0, 1), stats.BestOpponent);
        Assert.Equal(new ChallengerOpponentDto(12, "Second", 0, 1, 0), stats.ToughestOpponent);
        Assert.Equal(new EquipmentWinRateDto("Sword", 4, 2, 1, 50m), Assert.Single(stats.Equipment.Weapons));
        Assert.Equal(new EquipmentWinRateDto("Haste", 4, 2, 1, 50m), Assert.Single(stats.Equipment.Bonuses));

        var recent = Assert.IsType<ChallengerStatsResponse>(
            await client.GetFromJsonAsync<ChallengerStatsResponse>("/api/challenger/10/stats?period=7d", JsonOptions));
        Assert.Equal((1, 1, 1), (recent.Wins, recent.Losses, recent.Draws));
        Assert.Equal(4, recent.TotalMatches);
        Assert.Equal("/api/challenger/11/avatar", recent.BestOpponent?.AvatarUrl);
        Assert.Equal(1, recent.Trend!.Sum(day => day.Draws));
        Assert.Equal(3, Assert.Single(recent.Equipment.Weapons).Trend!.Sum(day => day.Appearances));
        var ranked = Assert.Single((await client.GetFromJsonAsync<List<RankedChallengerResponse>>(
            "/api/leaderboard?period=7d&limit=1&search=SECOND", JsonOptions))!);
        Assert.Equal(2, ranked.Rank);
        Assert.Equal(3, ranked.Score);

        var newcomer = await client.GetFromJsonAsync<ChallengerStatsResponse>("/api/challenger/13/stats", JsonOptions);
        Assert.NotNull(newcomer);
        Assert.Empty(newcomer.Matches);
        Assert.Null(newcomer.BestOpponent);
        Assert.Null(newcomer.ToughestOpponent);
        using var unknown = await client.GetAsync("/api/challenger/999/stats");
        Assert.Equal(HttpStatusCode.NotFound, unknown.StatusCode);
    }

    [Fact]
    public async Task GetEquipmentStats_EmptyDatabase_ReturnsAllCollections()
    {
        await using var factory = new CustomWebApplicationFactory();
        using var client = factory.CreateClient();

        var response = await client.GetAsync("/api/stats/equipment");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var root = document.RootElement;
        Assert.True(root.TryGetProperty("weapons", out var weapons));
        Assert.True(root.TryGetProperty("offhandItems", out var offhandItems));
        Assert.True(root.TryGetProperty("bonuses", out var bonuses));
        Assert.Equal(JsonValueKind.Array, weapons.ValueKind);
        Assert.Equal(JsonValueKind.Array, offhandItems.ValueKind);
        Assert.Equal(JsonValueKind.Array, bonuses.ValueKind);
        Assert.Empty(weapons.EnumerateArray());
        Assert.Empty(offhandItems.EnumerateArray());
        Assert.Empty(bonuses.EnumerateArray());
    }

    [Fact]
    public async Task GetEquipmentStats_AggregatesAppearancesWinsAndDrawsPerCategory()
    {
        await using var factory = new CustomWebApplicationFactory();
        using var client = factory.CreateClient();
        await factory.SeedDatabaseAsync(ctx =>
        {
            void AddMatch(int outcome, params (int Slot, MatchItemCategory Category, string ItemName)[] uses)
            {
                var matchId = Guid.NewGuid();
                var startedAt = DateTime.UtcNow;
                ctx.Matches.Add(new PersistedMatch
                {
                    Id = matchId,
                    StartedAt = startedAt,
                    Lifecycle = MatchLifecycle.Finished,
                    LatestTurnNumber = 1
                });
                ctx.MatchParticipants.AddRange(
                    new MatchParticipant { MatchId = matchId, Slot = 1, FighterId = $"{matchId}-1", DisplayName = "Fighter 1" },
                    new MatchParticipant { MatchId = matchId, Slot = 2, FighterId = $"{matchId}-2", DisplayName = "Fighter 2" });
                ctx.MatchTurns.Add(new MatchTurn
                {
                    MatchId = matchId,
                    TurnNumber = 1,
                    PayloadVersion = 1,
                    PayloadJson = "{}"
                });
                ctx.MatchResults.Add(new MatchResult { MatchId = matchId, TerminalTurnNumber = 1, Outcome = outcome });
                ctx.MatchItemUses.AddRange(uses.Select(use => new MatchItemUse
                {
                    MatchId = matchId,
                    FighterSlot = use.Slot,
                    Category = use.Category,
                    ItemName = use.ItemName
                }));
            }

            AddMatch(1,
                (1, MatchItemCategory.Weapon, "Sword"), (2, MatchItemCategory.Weapon, "Axe"),
                (1, MatchItemCategory.Offhand, "Buckler"), (2, MatchItemCategory.Offhand, "Shield"),
                (1, MatchItemCategory.Bonus, "Haste"), (2, MatchItemCategory.Bonus, "Poison"));
            AddMatch(2,
                (1, MatchItemCategory.Weapon, "Sword"), (2, MatchItemCategory.Weapon, "Axe"),
                (1, MatchItemCategory.Offhand, "Shield"), (2, MatchItemCategory.Offhand, "Buckler"),
                (1, MatchItemCategory.Bonus, "Haste"), (2, MatchItemCategory.Bonus, "Poison"));
            AddMatch(0,
                (1, MatchItemCategory.Weapon, "Sword"), (2, MatchItemCategory.Weapon, "Bow"),
                (1, MatchItemCategory.Offhand, "Buckler"), (2, MatchItemCategory.Offhand, "Shield"),
                (1, MatchItemCategory.Bonus, "Haste"));
        });

        var response = await client.GetAsync("/api/stats/equipment");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var root = document.RootElement;

        var weapons = root.GetProperty("weapons").EnumerateArray().ToArray();
        Assert.Equal(new[] { "Axe", "Sword", "Bow" }, weapons.Select(item => item.GetProperty("itemName").GetString()));
        Assert.Equal(2, weapons[0].GetProperty("appearances").GetInt32());
        Assert.Equal(1, weapons[0].GetProperty("wins").GetInt32());
        Assert.Equal(0, weapons[0].GetProperty("draws").GetInt32());
        Assert.Equal(50m, weapons[0].GetProperty("winRatePercent").GetDecimal());
        Assert.Equal(3, weapons[1].GetProperty("appearances").GetInt32());
        Assert.Equal(1, weapons[1].GetProperty("wins").GetInt32());
        Assert.Equal(1, weapons[1].GetProperty("draws").GetInt32());
        Assert.Equal(33.33m, weapons[1].GetProperty("winRatePercent").GetDecimal());

        var offhands = root.GetProperty("offhandItems").EnumerateArray().ToArray();
        Assert.Equal("Buckler", offhands[0].GetProperty("itemName").GetString());
        Assert.Equal(3, offhands[0].GetProperty("appearances").GetInt32());
        Assert.Equal(2, offhands[0].GetProperty("wins").GetInt32());
        Assert.Equal(1, offhands[0].GetProperty("draws").GetInt32());
        Assert.Equal(66.67m, offhands[0].GetProperty("winRatePercent").GetDecimal());

        var bonuses = root.GetProperty("bonuses").EnumerateArray().ToArray();
        Assert.Equal(new[] { "Poison", "Haste" }, bonuses.Select(item => item.GetProperty("itemName").GetString()));
        Assert.Equal(2, bonuses[0].GetProperty("appearances").GetInt32());
        Assert.Equal(1, bonuses[0].GetProperty("wins").GetInt32());
        Assert.Equal(50m, bonuses[0].GetProperty("winRatePercent").GetDecimal());
        Assert.Equal(3, bonuses[1].GetProperty("appearances").GetInt32());
        Assert.Equal(1, bonuses[1].GetProperty("draws").GetInt32());
        Assert.Equal(33.33m, bonuses[1].GetProperty("winRatePercent").GetDecimal());
    }

    [Fact]
    public async Task GetChallengersStream_ConnectsAndStreamsEvents()
    {
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        var request = new HttpRequestMessage(HttpMethod.Get, "/api/challenger/stream");
        var response = await _client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cts.Token);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("text/event-stream", response.Content.Headers.ContentType?.MediaType);

        using var stream = await response.Content.ReadAsStreamAsync(cts.Token);
        using var reader = new StreamReader(stream);

        // Allow handler to enter the enumeration loop
        await Task.Delay(100, cts.Token);

        // Publish an event via notification service
        var notificationService = _factory.Services.GetRequiredService<INewcomerNotificationService>();
        await notificationService.PublishAsync(new ChallengerNewcomerEvent(999, "StreamKnight", DateTime.UtcNow, null));

        var line = await reader.ReadLineAsync(cts.Token);
        Assert.NotNull(line);
        Assert.StartsWith("data: ", line);
        Assert.Contains("StreamKnight", line);
    }

    [Fact]
    public async Task GetMatches_ReturnsOk()
    {
        var response = await _client.GetAsync("/api/match");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var content = await response.Content.ReadFromJsonAsync<List<MatchDto>>(JsonOptions);
        Assert.NotNull(content);
    }

    [Fact]
    public async Task GetLobby_ReturnsOk()
    {
        var response = await _client.GetAsync("/api/lobby/status");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var content = await response.Content.ReadFromJsonAsync<LobbyStatusResponse>(JsonOptions);
        Assert.NotNull(content);
        Assert.NotNull(content.Players);
        Assert.NotNull(content.Queue);
    }

    [Fact]
    public async Task GetLobby_AliasOnTheJoinRoute_ReturnsTheSameStatus()
    {
        // The desktop client's "lobby" command reads /api/lobby.
        var alias = await _client.GetAsync("/api/lobby");
        Assert.Equal(HttpStatusCode.OK, alias.StatusCode);

        var status = await _client.GetAsync("/api/lobby/status");
        Assert.Equal(HttpStatusCode.OK, status.StatusCode);

        var aliasBody = await alias.Content.ReadFromJsonAsync<LobbyStatusResponse>(JsonOptions);
        var statusBody = await status.Content.ReadFromJsonAsync<LobbyStatusResponse>(JsonOptions);
        Assert.NotNull(aliasBody);
        Assert.NotNull(statusBody);
        Assert.Equal(statusBody.WaitingCount, aliasBody.WaitingCount);
    }

    [Fact]
    public async Task Lobby_ReportsTheMatchIdAndOpponentForAMatchedPlayer()
    {
        var seedsProvider = _factory.Services.GetRequiredService<IOtpSeedsProvider>();
        var matchService = _factory.Services.GetRequiredService<ILobbyMatchService>();

        await ClearReadyFlagsAsync();

        await seedsProvider.ForceAdd("LobbyMatchA", "SEED-A");
        await seedsProvider.ForceAdd("LobbyMatchB", "SEED-B");
        await seedsProvider.ForceAdd("LobbyMatchC", "SEED-C");
        await seedsProvider.SetReady("LobbyMatchA", true);
        await seedsProvider.SetReady("LobbyMatchB", true);

        var outcome = await matchService.TryStartMatchesAsync();
        var match = Assert.Single(outcome.StartedMatches);

        var response = await _client.GetAsync("/api/lobby/status");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var content = await response.Content.ReadFromJsonAsync<LobbyStatusResponse>(JsonOptions);
        Assert.NotNull(content);

        // Both challengers of the match see it.
        var a = Assert.Single(content.Players, p => p.Name == "LobbyMatchA");
        Assert.Equal("in_game", a.Status);
        Assert.Equal(match.Id, a.MatchId!.Value);
        Assert.Equal("LobbyMatchB", a.Opponent);

        var b = Assert.Single(content.Players, p => p.Name == "LobbyMatchB");
        Assert.Equal("in_game", b.Status);
        Assert.Equal(match.Id, b.MatchId!.Value);
        Assert.Equal("LobbyMatchA", b.Opponent);

        // A challenger who is not fighting has no match.
        var c = Assert.Single(content.Players, p => p.Name == "LobbyMatchC");
        Assert.NotEqual("in_game", c.Status);
        Assert.Null(c.MatchId);
        Assert.Null(c.Opponent);
    }

    [Fact]
    public async Task Lobby_LoggedInUserAppearsUnready_AndCanBeMarkedReadyViaPost()
    {
        var seedsProvider = _factory.Services.GetRequiredService<IOtpSeedsProvider>();
        var authService = _factory.Services.GetRequiredService<IAuthService>();
        await seedsProvider.ForceAdd("LobbyKnight", "SEED123");

        var token = authService.GenerateToken(new ChallengerModel
        {
            Id = 42,
            ChallengerName = "LobbyKnight",
            Secret = "secret"
        });

        // 1. Get lobby: challenger appears with isReady = false / unready
        var response1 = await _client.GetAsync("/api/lobby/status");
        Assert.Equal(HttpStatusCode.OK, response1.StatusCode);

        var content1 = await response1.Content.ReadFromJsonAsync<LobbyStatusResponse>(JsonOptions);
        Assert.NotNull(content1);
        Assert.Contains(content1.Players, p => p.Name == "LobbyKnight" && !p.IsReady && p.Status == "unready");

        // 2. Unauthenticated POST /api/lobby returns 401 Unauthorized
        var joinReq = new LobbyJoinRequest("LobbyKnight", true);
        var unauthResponse = await _client.PostAsJsonAsync("/api/lobby", joinReq);
        Assert.Equal(HttpStatusCode.Unauthorized, unauthResponse.StatusCode);

        // 3. Authenticated POST /api/lobby marks challenger ready. Nobody opposes, so the
        //    request waits and finally gives up with 408.
        var authRequest = new HttpRequestMessage(HttpMethod.Post, "/api/lobby")
        {
            Content = JsonContent.Create(joinReq)
        };
        authRequest.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        var postResponse = await _client.SendAsync(authRequest);
        Assert.Equal(HttpStatusCode.RequestTimeout, postResponse.StatusCode);

        // 4. Get lobby: challenger appears with isReady = true / ready
        var response2 = await _client.GetAsync("/api/lobby/status");
        Assert.Equal(HttpStatusCode.OK, response2.StatusCode);

        var content2 = await response2.Content.ReadFromJsonAsync<LobbyStatusResponse>(JsonOptions);
        Assert.NotNull(content2);
        Assert.Contains(content2.Players, p => p.Name == "LobbyKnight" && p.IsReady && p.Status == "ready");

        // 5. A challenger with no session returns 404 - the token must name that challenger.
        var strangerToken = authService.GenerateToken(new ChallengerModel
        {
            Id = 43,
            ChallengerName = "NonExistentKnight",
            Secret = "secret"
        });

        var badReq = new LobbyJoinRequest("NonExistentKnight", true);
        var badAuthRequest = new HttpRequestMessage(HttpMethod.Post, "/api/lobby")
        {
            Content = JsonContent.Create(badReq)
        };
        badAuthRequest.Headers.Authorization = new AuthenticationHeaderValue("Bearer", strangerToken);
        var badPostResponse = await _client.SendAsync(badAuthRequest);
        Assert.Equal(HttpStatusCode.NotFound, badPostResponse.StatusCode);

        await seedsProvider.SetReady("LobbyKnight", false);
    }

    [Fact]
    public async Task Lobby_TwoReadyChallengers_StartAMatchAndReportItsId()
    {
        var seedsProvider = _factory.Services.GetRequiredService<IOtpSeedsProvider>();
        var authService = _factory.Services.GetRequiredService<IAuthService>();

        await ClearReadyFlagsAsync();

        await seedsProvider.ForceAdd("MatchKnightA", "SEED-A");
        await seedsProvider.ForceAdd("MatchKnightB", "SEED-B");

        var tokenA = authService.GenerateToken(new ChallengerModel
        {
            Id = 101,
            ChallengerName = "MatchKnightA",
            Secret = "secret"
        });

        var tokenB = authService.GenerateToken(new ChallengerModel
        {
            Id = 102,
            ChallengerName = "MatchKnightB",
            Secret = "secret"
        });

        // Both challengers press ready. The first one waits for an opponent, the second
        // one completes the pair - and the first one learns about the match it joined.
        var firstRequest = PostLobbyAsync(tokenA, "MatchKnightA", true);
        var secondRequest = PostLobbyAsync(tokenB, "MatchKnightB", true);

        var responses = await Task.WhenAll(firstRequest, secondRequest);
        Assert.All(responses, r => Assert.Equal(HttpStatusCode.OK, r.StatusCode));

        var bodies = new List<LobbyJoinResponse>();
        foreach (var response in responses)
        {
            var body = await response.Content.ReadFromJsonAsync<LobbyJoinResponse>(JsonOptions);
            Assert.NotNull(body);
            Assert.True(body.Success);
            Assert.NotNull(body.MatchId);
            Assert.NotNull(body.Opponent);
            bodies.Add(body);
        }

        // Both challengers are told about the same match.
        Assert.Equal(bodies[0].MatchId, bodies[1].MatchId);
        Assert.Equal("MatchKnightB", bodies[0].Opponent);
        Assert.Equal("MatchKnightA", bodies[1].Opponent);
    }

    [Fact]
    public async Task Lobby_RejectsABodyThatNamesAnotherChallenger()
    {
        var seedsProvider = _factory.Services.GetRequiredService<IOtpSeedsProvider>();
        var authService = _factory.Services.GetRequiredService<IAuthService>();

        await seedsProvider.ForceAdd("OwnerKnight", "SEED-OWNER");
        await seedsProvider.ForceAdd("VictimKnight", "SEED-VICTIM");

        var ownerToken = authService.GenerateToken(new ChallengerModel
        {
            Id = 301,
            ChallengerName = "OwnerKnight",
            Secret = "secret"
        });

        // The caller tries to ready somebody else.
        var response = await PostLobbyAsync(ownerToken, "VictimKnight", true);
        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);

        // The victim's ready flag was not touched.
        var lobby = await seedsProvider.GetLobbyUsers();
        var victim = Assert.Single(lobby, u => u.Name == "VictimKnight");
        Assert.False(victim.IsReady);
    }

    [Fact]
    public async Task Lobby_AcceptsAPostThatOmitsTheChallengerName()
    {
        var seedsProvider = _factory.Services.GetRequiredService<IOtpSeedsProvider>();
        var authService = _factory.Services.GetRequiredService<IAuthService>();

        await seedsProvider.ForceAdd("SilentKnight", "SEED-SILENT");

        var token = authService.GenerateToken(new ChallengerModel
        {
            Id = 302,
            ChallengerName = "SilentKnight",
            Secret = "secret"
        });

        var request = new HttpRequestMessage(HttpMethod.Post, "/api/lobby")
        {
            Content = JsonContent.Create(new LobbyJoinRequest(null, true))
        };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);

        // The token identifies the caller, so the request is accepted. Nobody opposes,
        // so it waits and gives up with 408.
        var response = await _client.SendAsync(request);
        Assert.Equal(HttpStatusCode.RequestTimeout, response.StatusCode);

        var lobby = await seedsProvider.GetLobbyUsers();
        var knight = Assert.Single(lobby, u => u.Name == "SilentKnight");
        Assert.True(knight.IsReady);

        await seedsProvider.SetReady("SilentKnight", false);
    }

    [Fact]
    public async Task Lobby_RejectsATokenThatDoesNotIdentifyAChallenger()
    {
        var authService = _factory.Services.GetRequiredService<IAuthService>();

        // A token without a usable name claim - the caller cannot be identified.
        var token = authService.GenerateToken(new ChallengerModel
        {
            Id = 303,
            ChallengerName = "",
            Secret = "secret"
        });

        var response = await PostLobbyAsync(token, "Anyone", true);
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Lobby_WaitsForAnOpponentBeforeItGivesUp()
    {
        var seedsProvider = _factory.Services.GetRequiredService<IOtpSeedsProvider>();
        var authService = _factory.Services.GetRequiredService<IAuthService>();

        await ClearReadyFlagsAsync();

        await seedsProvider.ForceAdd("WaitingKnight", "SEED-WAIT");

        var token = authService.GenerateToken(new ChallengerModel
        {
            Id = 304,
            ChallengerName = "WaitingKnight",
            Secret = "secret"
        });

        var clock = System.Diagnostics.Stopwatch.StartNew();
        var response = await PostLobbyAsync(token, "WaitingKnight", true);
        clock.Stop();

        // No opponent showed up: the request waits for the lobby timeout and answers 408.
        Assert.Equal(HttpStatusCode.RequestTimeout, response.StatusCode);
        Assert.True(clock.ElapsedMilliseconds >= 500, $"the request returned after {clock.ElapsedMilliseconds} ms");

        var body = await response.Content.ReadFromJsonAsync<LobbyJoinResponse>(JsonOptions);
        Assert.NotNull(body);
        Assert.False(body.Success);
        Assert.Null(body.MatchId);

        await seedsProvider.SetReady("WaitingKnight", false);
    }

    [Fact]
    public async Task Lobby_RefusesToReadyAChallengerWhoIsAlreadyFighting()
    {
        var seedsProvider = _factory.Services.GetRequiredService<IOtpSeedsProvider>();
        var authService = _factory.Services.GetRequiredService<IAuthService>();

        await ClearReadyFlagsAsync();

        await seedsProvider.ForceAdd("BusyKnightA", "SEED-A");
        await seedsProvider.ForceAdd("BusyKnightB", "SEED-B");

        var tokenA = authService.GenerateToken(new ChallengerModel
        {
            Id = 401,
            ChallengerName = "BusyKnightA",
            Secret = "secret"
        });

        var tokenB = authService.GenerateToken(new ChallengerModel
        {
            Id = 402,
            ChallengerName = "BusyKnightB",
            Secret = "secret"
        });

        // Both challengers press ready - a match starts.
        var started = await Task.WhenAll(
            PostLobbyAsync(tokenA, "BusyKnightA", true),
            PostLobbyAsync(tokenB, "BusyKnightB", true));

        Assert.All(started, r => Assert.Equal(HttpStatusCode.OK, r.StatusCode));

        // The first challenger is now in a match and must not be matched again.
        var conflict = await PostLobbyAsync(tokenA, "BusyKnightA", true);
        Assert.Equal(HttpStatusCode.Conflict, conflict.StatusCode);

        var body = await conflict.Content.ReadFromJsonAsync<LobbyJoinResponse>(JsonOptions);
        Assert.NotNull(body);
        Assert.False(body.Success);
        Assert.Contains("already in match", body.Message);
    }

    /// <summary>
    /// The lobby is shared by every test in this class - a challenger left ready by an
    /// earlier test would be paired instead of the challenger a test means to pair.
    /// </summary>
    private async Task ClearReadyFlagsAsync()
    {
        var seedsProvider = _factory.Services.GetRequiredService<IOtpSeedsProvider>();
        var lobby = await seedsProvider.GetLobbyUsers();
        foreach (var user in lobby.Where(u => u.IsReady))
        {
            await seedsProvider.SetReady(user.Name, false);
        }
    }

    private async Task<HttpResponseMessage> PostLobbyAsync(string token, string challengerName, bool isReady)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, "/api/lobby")
        {
            Content = JsonContent.Create(new LobbyJoinRequest(challengerName, isReady))
        };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return await _client.SendAsync(request);
    }

    /// <summary>
    /// Reads the next "data: {json}" frame of a Server-Sent Events response.
    /// </summary>
    private static async Task<MatchEventFrameDto> ReadFrameAsync(StreamReader reader, CancellationToken cancellationToken)
    {
        var json = await ReadRawFrameAsync(reader, cancellationToken);
        return JsonSerializer.Deserialize<MatchEventFrameDto>(json, JsonOptions)
               ?? throw new InvalidOperationException("The event frame was not a match frame.");
    }

    /// <summary>
    /// Reads the payload of the next "data: {json}" frame of a Server-Sent Events
    /// response as it goes over the wire - the raw text, not a deserialized object.
    /// The clients read the field names case-sensitively, so the spelling on the
    /// wire is the contract.
    /// </summary>
    private static async Task<string> ReadRawFrameAsync(StreamReader reader, CancellationToken cancellationToken)
    {
        while (true)
        {
            var line = await reader.ReadLineAsync(cancellationToken);
            if (line is null)
            {
                throw new InvalidOperationException("The event stream ended before a frame arrived.");
            }

            if (!line.StartsWith("data: ", StringComparison.Ordinal))
            {
                continue;
            }

            return line["data: ".Length..];
        }
    }

    [Fact]
    public async Task GetMatches_ListsTheStartedMatch()
    {
        var seedsProvider = _factory.Services.GetRequiredService<IOtpSeedsProvider>();
        var authService = _factory.Services.GetRequiredService<IAuthService>();
        var matchService = _factory.Services.GetRequiredService<ILobbyMatchService>();

        await seedsProvider.ForceAdd("ListedKnightA", "SEED-A");
        await seedsProvider.ForceAdd("ListedKnightB", "SEED-B");
        await seedsProvider.SetReady("ListedKnightA", true);
        await seedsProvider.SetReady("ListedKnightB", true);

        var outcome = await matchService.TryStartMatchesAsync();
        var match = Assert.Single(outcome.StartedMatches);

        var response = await _client.GetAsync("/api/match");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var content = await response.Content.ReadFromJsonAsync<List<MatchDto>>(JsonOptions);
        Assert.NotNull(content);
        Assert.Contains(content, m => m.Id == match.Id.ToString()
                                      && m.Challenger1 == "ListedKnightA"
                                      && m.Challenger2 == "ListedKnightB"
                                      && m.Status == "InProgress");
    }

    [Fact]
    public async Task MatchState_ReturnsTheSnapshotOfALiveMatch()
    {
        var seedsProvider = _factory.Services.GetRequiredService<IOtpSeedsProvider>();
        var matchService = _factory.Services.GetRequiredService<ILobbyMatchService>();

        await seedsProvider.ForceAdd("StateKnightA", "SEED-A");
        await seedsProvider.ForceAdd("StateKnightB", "SEED-B");
        await seedsProvider.SetReady("StateKnightA", true);
        await seedsProvider.SetReady("StateKnightB", true);

        var outcome = await matchService.TryStartMatchesAsync();
        var match = Assert.Single(outcome.StartedMatches);

        var response = await _client.GetAsync($"/api/match/{match.Id}/state");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var state = await response.Content.ReadFromJsonAsync<MatchStateDto>(JsonOptions);
        Assert.NotNull(state);
        Assert.Equal(match.Id.ToString(), state.MatchId);
        Assert.Equal("InProgress", state.Status);
        Assert.Equal("StateKnightA", state.Fighter1.Name);
        Assert.Equal("StateKnightB", state.Fighter2.Name);
        Assert.Equal(3, state.Fighter1.HitPoints);
        Assert.Equal(19, state.BoundsMax.X);
        Assert.Equal(2, state.Bonuses.Count);
    }

    [Fact]
    public async Task FinishedMatch_IsAvailableFromHistoryWithoutAnInMemoryGame()
    {
        var manager = new GameManager();
        var game = manager.CreateGame("HistoryA", "HistoryB");
        var store = _factory.Services.GetRequiredService<MatchHistoryStore>();
        var count = 0;
        while (game.Status == GameStatus.InProgress && count++ < 200)
        {
            var turn = game.CalculateTurn();
            await store.SaveTurnAsync(new MatchEventFrameDto(game.Id.ToString(), "turn", turn.TurnNumber,
                turn.Events.Select(MatchMapper.ToDto).ToList(), MatchMapper.ToDto(turn.StateAfterTurn)), game.StartedAt);
        }
        Assert.NotEqual(GameStatus.InProgress, game.Status);

        var frames = await _client.GetFromJsonAsync<List<MatchEventFrameDto>>($"/api/match/{game.Id}/history", JsonOptions);
        Assert.NotNull(frames);
        Assert.Equal(count, frames.Count);
        Assert.Equal(Enumerable.Range(1, count), frames.Select(f => f.TurnNumber));
        Assert.Equal(game.Status.ToString(), frames[^1].State.Status);
        var state = await _client.GetFromJsonAsync<MatchStateDto>($"/api/match/{game.Id}/state", JsonOptions);
        Assert.Equal(frames[^1].State.Status, state!.Status);
        var detail = await _client.GetFromJsonAsync<MatchDto>($"/api/match/{game.Id}", JsonOptions);
        Assert.Equal(game.Id.ToString(), detail!.Id);
        var matches = await _client.GetFromJsonAsync<List<MatchDto>>("/api/match", JsonOptions);
        Assert.Contains(matches!, m => m.Id == game.Id.ToString());
        Assert.Equal(HttpStatusCode.NotFound, (await _client.GetAsync($"/api/match/{Guid.NewGuid()}/history")).StatusCode);
    }

    [Fact]
    public async Task MatchState_UnknownMatch_ReturnsNotFound()
    {
        var response = await _client.GetAsync("/api/match/11111111-2222-3333-4444-555555555555/state");
        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task MatchState_WritesTheStateInCamelCase()
    {
        var seedsProvider = _factory.Services.GetRequiredService<IOtpSeedsProvider>();
        var matchService = _factory.Services.GetRequiredService<ILobbyMatchService>();

        await ClearReadyFlagsAsync();

        await seedsProvider.ForceAdd("CaseKnightA", "SEED-A");
        await seedsProvider.ForceAdd("CaseKnightB", "SEED-B");
        await seedsProvider.SetReady("CaseKnightA", true);
        await seedsProvider.SetReady("CaseKnightB", true);

        var outcome = await matchService.TryStartMatchesAsync();
        var match = Assert.Single(outcome.StartedMatches);

        var response = await _client.GetAsync($"/api/match/{match.Id}/state");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        // The raw body, not a deserialized object: the clients read the field names
        // case-sensitively, so the spelling on the wire is the contract. The other
        // tests of this file deserialize with PropertyNameCaseInsensitive = true and
        // would not notice a change of the casing.
        var raw = await response.Content.ReadAsStringAsync();

        Assert.Contains("\"matchId\"", raw);
        Assert.DoesNotContain("\"MatchId\"", raw);
        Assert.Contains("\"hitPoints\"", raw);
        Assert.DoesNotContain("\"HitPoints\"", raw);
    }

    [Fact]
    public async Task MatchStream_FirstFrameIsTheState()
    {
        var seedsProvider = _factory.Services.GetRequiredService<IOtpSeedsProvider>();
        var matchService = _factory.Services.GetRequiredService<ILobbyMatchService>();

        await seedsProvider.ForceAdd("StreamKnightA", "SEED-A");
        await seedsProvider.ForceAdd("StreamKnightB", "SEED-B");
        await seedsProvider.SetReady("StreamKnightA", true);
        await seedsProvider.SetReady("StreamKnightB", true);

        var outcome = await matchService.TryStartMatchesAsync();
        var match = Assert.Single(outcome.StartedMatches);

        using var cancellation = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        using var request = new HttpRequestMessage(HttpMethod.Get, $"/api/match/{match.Id}/stream");
        using var response = await _client.SendAsync(
            request,
            HttpCompletionOption.ResponseHeadersRead,
            cancellation.Token);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("text/event-stream", response.Content.Headers.ContentType?.MediaType);

        using var reader = new StreamReader(await response.Content.ReadAsStreamAsync(cancellation.Token));
        var frame = await ReadFrameAsync(reader, cancellation.Token);

        Assert.Equal("state", frame.Kind);
        Assert.Equal(match.Id.ToString(), frame.MatchId);
        Assert.Equal("StreamKnightA", frame.State.Fighter1.Name);
        Assert.Empty(frame.Events);
    }

    [Fact]
    public async Task MatchStream_PublishesTheResolvedTurns()
    {
        var seedsProvider = _factory.Services.GetRequiredService<IOtpSeedsProvider>();
        var matchService = _factory.Services.GetRequiredService<ILobbyMatchService>();

        await ClearReadyFlagsAsync();

        await seedsProvider.ForceAdd("TurnKnightA", "SEED-A");
        await seedsProvider.ForceAdd("TurnKnightB", "SEED-B");
        await seedsProvider.SetReady("TurnKnightA", true);
        await seedsProvider.SetReady("TurnKnightB", true);

        var outcome = await matchService.TryStartMatchesAsync();
        var match = Assert.Single(outcome.StartedMatches);

        using var cancellation = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        using var request = new HttpRequestMessage(HttpMethod.Get, $"/api/match/{match.Id}/stream");
        using var response = await _client.SendAsync(
            request,
            HttpCompletionOption.ResponseHeadersRead,
            cancellation.Token);

        using var reader = new StreamReader(await response.Content.ReadAsStreamAsync(cancellation.Token));

        // The first frame is the state, the next ones are the resolved turns.
        var state = await ReadFrameAsync(reader, cancellation.Token);
        Assert.Equal("state", state.Kind);

        MatchEventFrameDto? turn = null;
        for (var attempt = 0; attempt < 40 && turn is null; attempt++)
        {
            var frame = await ReadFrameAsync(reader, cancellation.Token);
            if (frame.Kind == "turn")
            {
                turn = frame;
            }
        }

        Assert.NotNull(turn);
        Assert.Equal(match.Id.ToString(), turn.MatchId);
        Assert.True(turn.TurnNumber > 0);
        Assert.NotEmpty(turn.Events);
    }

    [Fact]
    public async Task MatchStream_UnknownMatch_ReturnsNotFound()
    {
        var response = await _client.GetAsync("/api/match/11111111-2222-3333-4444-555555555555/stream");
        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task MatchStream_WritesTheFirstFrameInCamelCase()
    {
        var seedsProvider = _factory.Services.GetRequiredService<IOtpSeedsProvider>();
        var matchService = _factory.Services.GetRequiredService<ILobbyMatchService>();

        await ClearReadyFlagsAsync();

        await seedsProvider.ForceAdd("FrameCaseKnightA", "SEED-A");
        await seedsProvider.ForceAdd("FrameCaseKnightB", "SEED-B");
        await seedsProvider.SetReady("FrameCaseKnightA", true);
        await seedsProvider.SetReady("FrameCaseKnightB", true);

        var outcome = await matchService.TryStartMatchesAsync();
        var match = Assert.Single(outcome.StartedMatches);

        using var cancellation = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        using var request = new HttpRequestMessage(HttpMethod.Get, $"/api/match/{match.Id}/stream");
        using var response = await _client.SendAsync(
            request,
            HttpCompletionOption.ResponseHeadersRead,
            cancellation.Token);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        using var reader = new StreamReader(await response.Content.ReadAsStreamAsync(cancellation.Token));

        // The raw data line of the first frame - the clients parse the field names
        // case-sensitively, so the spelling on the wire is the contract.
        var raw = await ReadRawFrameAsync(reader, cancellation.Token);

        Assert.Contains("\"matchId\"", raw);
        Assert.DoesNotContain("\"MatchId\"", raw);
        Assert.Contains("\"hitPoints\"", raw);
        Assert.DoesNotContain("\"HitPoints\"", raw);
    }

    [Fact]
    public async Task GetMatchById_ReturnsTheMatch_And404sForAnUnknownId()
    {
        var seedsProvider = _factory.Services.GetRequiredService<IOtpSeedsProvider>();
        var matchService = _factory.Services.GetRequiredService<ILobbyMatchService>();

        await seedsProvider.ForceAdd("ByIdKnightA", "SEED-A");
        await seedsProvider.ForceAdd("ByIdKnightB", "SEED-B");
        await seedsProvider.SetReady("ByIdKnightA", true);
        await seedsProvider.SetReady("ByIdKnightB", true);

        var outcome = await matchService.TryStartMatchesAsync();
        var match = Assert.Single(outcome.StartedMatches);

        var found = await _client.GetAsync($"/api/match/{match.Id}");
        Assert.Equal(HttpStatusCode.OK, found.StatusCode);
        var body = await found.Content.ReadFromJsonAsync<MatchDto>(JsonOptions);
        Assert.NotNull(body);
        Assert.Equal(match.Id.ToString(), body.Id);

        var missing = await _client.GetAsync($"/api/match/{Guid.NewGuid()}");
        Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
    }

    [Fact]
    public async Task GetNewsFeed_ReturnsFinishedFightsNewestFirst()
    {
        var store = _factory.Services.GetRequiredService<MatchHistoryStore>();
        var older = Guid.NewGuid();
        var newer = Guid.NewGuid();
        var unfinished = Guid.NewGuid();
        var start = DateTime.UtcNow;

        await store.SaveTurnAsync(Frame(older, 3, "Finished", "Fighter1"), start.AddMinutes(-10));
        await store.SaveTurnAsync(Frame(unfinished, 1, "InProgress", "None"), start.AddMinutes(-1));
        await store.SaveTurnAsync(Frame(newer, 5, "Finished", "Fighter2"), start);

        var response = await _client.GetAsync("/api/news");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var items = await response.Content.ReadFromJsonAsync<List<NewsItemDto>>(JsonOptions);
        Assert.NotNull(items);

        // The database is shared across the tests in this class — earlier tests
        // may have left finished fights behind — so only the matches seeded here
        // are asserted on, in their relative order.
        var mine = items.Where(i => i.MatchId == newer || i.MatchId == older).ToList();
        Assert.Equal(2, mine.Count);

        Assert.Equal(newer, mine[0].MatchId);
        Assert.Equal("fighter2", mine[0].Outcome);
        Assert.Equal("Alice", mine[0].Fighter1);
        Assert.Equal("Bob", mine[0].Fighter2);
        Assert.Equal(older, mine[1].MatchId);
        Assert.Equal("fighter1", mine[1].Outcome);

        Assert.DoesNotContain(items, i => i.MatchId == unfinished);
    }

    [Fact]
    public async Task GetNewsFeed_ReportsDraws_AndClampsLimitToOneMinimum()
    {
        var store = _factory.Services.GetRequiredService<MatchHistoryStore>();
        var first = Guid.NewGuid();
        var second = Guid.NewGuid();
        var start = DateTime.UtcNow;

        await store.SaveTurnAsync(Frame(first, 2, "Finished", "Draw"), start.AddMinutes(-5));
        await store.SaveTurnAsync(Frame(second, 2, "Finished", "Draw"), start);

        // limit=0 clamps to 1: only the newest draw comes back.
        var response = await _client.GetAsync("/api/news?limit=0");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var items = await response.Content.ReadFromJsonAsync<List<NewsItemDto>>(JsonOptions);
        Assert.NotNull(items);
        var item = Assert.Single(items);
        Assert.Equal(second, item.MatchId);
        Assert.Equal("draw", item.Outcome);
        Assert.Equal("Alice", item.Fighter1);
        Assert.Equal("Bob", item.Fighter2);
    }

    private static MatchEventFrameDto Frame(Guid id, int turn, string status, string winner)
    {
        var pos = new PositionDto(1, 2);
        FighterStateDto Fighter(string name) => new(name, name, pos, "North", 10, 10, true, false, "Sword", "None", [], 0);
        var state = new MatchStateDto(id.ToString(), status, winner, turn, pos, pos, Fighter("Alice"), Fighter("Bob"), []);
        return new MatchEventFrameDto(id.ToString(), "turn", turn, [new MatchEventDto("Attack", "hit", "Alice", pos, 3)], state);
    }
}
