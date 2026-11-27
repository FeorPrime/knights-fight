using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using KnightFight.Bot;

namespace KnightFight.Bot.Tests;

public class BotIntegrationTests : IClassFixture<CustomWebApplicationFactory>
{
    private readonly CustomWebApplicationFactory _factory;

    public BotIntegrationTests(CustomWebApplicationFactory factory) => _factory = factory;

    [Fact]
    public async Task BotRegistersAndAuthenticatesAgainstApi()
    {
        using var http = _factory.CreateClient();
        http.BaseAddress = new Uri(http.BaseAddress!, "/api/");
        var auth = new AuthClient(http);
        var name = "bot" + Guid.NewGuid().ToString("N")[..12];
        await auth.RegisterAsync(name, "a-strong-test-secret", CancellationToken.None);
        var session = await auth.LoginAsync(name, "a-strong-test-secret", CancellationToken.None);
        Assert.NotEmpty(session.Jwt);
        Assert.Equal(6, BotStrategy.GenerateOtp(session.OtpSeed, DateTimeOffset.UtcNow).Length);
        http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", session.Jwt);
        using var response = await http.PostAsJsonAsync("lobby", new { challengerName = name, isReady = false });
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Theory]
    [InlineData(59, "287082")]
    [InlineData(1111111109, "081804")]
    [InlineData(1111111111, "050471")]
    public void OtpMatchesRfc6238(long seconds, string expected)
    {
        Assert.Equal(expected, BotStrategy.GenerateOtp("GEZDGNBVGY3TQOJQGEZDGNBVGY3TQOJQ", DateTimeOffset.FromUnixTimeSeconds(seconds)));
    }

    [Theory]
    [InlineData("Sword", 6, 5, "hit_main")]
    [InlineData("Spear", 7, 5, "hit_main")]
    [InlineData("Bow", 8, 5, "hit_main")]
    [InlineData("Sword", 8, 5, "move")]
    public void StrategyAttacksOrApproaches(string weapon, int x, int y, string expected)
    {
        var me = Fighter("bot", 5, 5, "East", weapon);
        var enemy = Fighter("enemy", x, y, "West", "Sword");
        var state = new MatchState("match", "InProgress", "", 1, new Position(0, 0), new Position(19, 19), me, enemy, default);
        Assert.Equal(expected, BotStrategy.Choose(state, "bot"));
        Assert.Null(BotStrategy.Choose(state with { Status = "Finished" }, "bot"));
        Assert.Null(BotStrategy.Choose(state, "someone else"));
    }

    private static FighterState Fighter(string name, int x, int y, string direction, string weapon) =>
        new(name, name, new Position(x, y), direction, 3, 3, true, false, weapon, "Shield", [], 0);
}