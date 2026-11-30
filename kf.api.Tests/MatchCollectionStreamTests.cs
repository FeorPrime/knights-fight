using System.Net;
using System.Text.Json;
using KnightFight.Api.Features.Matches;
using KnightFight.Api.Infrastructure;
using KnightFight.Api.Models.Responses;
using KnightFight.Api.Infrastructure.Services;
using KnightFight.Api.Models.Mappers;
using KnightFight.Game.Engine;
using KnightFight.Game.Management;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;

namespace KnightFight.Api.Tests;

public class MatchCollectionStreamTests
{
    [Fact]
    public async Task Stream_ReportsInitialGamesAndChangesForEachSubscriber()
    {
        await using var factory = new CustomWebApplicationFactory();
        using var client = factory.CreateClient();
        var manager = factory.Services.GetRequiredService<IGameManager>();
        var store = factory.Services.GetRequiredService<MatchHistoryStore>();
        var first = await CreateMatch(manager, store, "CollectionA", "CollectionB");
        using var cancellation = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        using var response = await client.GetAsync("/api/match/stream", HttpCompletionOption.ResponseHeadersRead, cancellation.Token);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("text/event-stream", response.Content.Headers.ContentType?.MediaType);
        using var reader = new StreamReader(await response.Content.ReadAsStreamAsync(cancellation.Token));
        var initial = await ReadFrame(reader, cancellation.Token);
        Assert.Equal(first.Id.ToString(), Assert.Single(initial).Id);
        Assert.Equal("InProgress", initial[0].Status);

        using var secondResponse = await client.GetAsync("/api/match/stream", HttpCompletionOption.ResponseHeadersRead, cancellation.Token);
        using var secondReader = new StreamReader(await secondResponse.Content.ReadAsStreamAsync(cancellation.Token));
        Assert.Single(await ReadFrame(secondReader, cancellation.Token));
        var second = await CreateMatch(manager, store, "CollectionC", "CollectionD");
        Assert.Equal(2, (await ReadFrame(reader, cancellation.Token)).Length);
        Assert.Equal(2, (await ReadFrame(secondReader, cancellation.Token)).Length);

        var dbFactory = factory.Services.GetRequiredService<Microsoft.EntityFrameworkCore.IDbContextFactory<KfContext>>();
        await using var db = await dbFactory.CreateDbContextAsync();
        var firstMatch = (await db.Matches.FindAsync(first.Id))!;
        firstMatch.Lifecycle = KnightFight.Api.Models.Entities.MatchLifecycle.Interrupted;
        await db.SaveChangesAsync();
        Assert.Equal(second.Id.ToString(), Assert.Single(await ReadFrame(reader, cancellation.Token)).Id);
        Assert.Equal(second.Id.ToString(), Assert.Single(await ReadFrame(secondReader, cancellation.Token)).Id);
        var secondMatch = (await db.Matches.FindAsync(second.Id))!;
        secondMatch.Lifecycle = KnightFight.Api.Models.Entities.MatchLifecycle.Interrupted;
        await db.SaveChangesAsync();
        Assert.Empty(await ReadFrame(reader, cancellation.Token));
        Assert.Empty(await ReadFrame(secondReader, cancellation.Token));
        cancellation.Cancel();
    }

    [Fact]
    public async Task Stream_InitiallyEmpty_UsesCamelCaseAndObservesCancellation()
    {
        await using var factory = new CustomWebApplicationFactory();
        using var client = factory.CreateClient();
        using var cancellation = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        using var response = await client.GetAsync("/api/match/stream", HttpCompletionOption.ResponseHeadersRead, cancellation.Token);
        using var reader = new StreamReader(await response.Content.ReadAsStreamAsync(cancellation.Token));
        Assert.Empty(await ReadFrame(reader, cancellation.Token));
        await CreateMatch(factory.Services.GetRequiredService<IGameManager>(),
            factory.Services.GetRequiredService<MatchHistoryStore>(), "CaseA", "CaseB");
        string? line;
        do { line = await reader.ReadLineAsync(cancellation.Token); }
        while (line is not null && !line.StartsWith("data: "));
        Assert.NotNull(line);
        Assert.Contains("\"challenger1\":\"CaseA\"", line);
        Assert.Contains("\"startedAt\"", line);
        cancellation.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(async () =>
        {
            while (await reader.ReadLineAsync(cancellation.Token) is not null) { }
        });
    }

    [Fact]
    public async Task Stream_StopsWhenRequestIsCancelled()
    {
        await using var factory = new CustomWebApplicationFactory();
        using var client = factory.CreateClient();
        var endpoint = new MatchCollectionStream(factory.Services.GetRequiredService<MatchHistoryStore>()) { UriPattern = ApiMap.Match.COLLECTION_STREAM };
        var context = new DefaultHttpContext();
        await using var body = new MemoryStream();
        context.Response.Body = body;
        using var cancellation = new CancellationTokenSource();
        var stream = endpoint.Stream(context, cancellation.Token);
        cancellation.Cancel();
        await stream.WaitAsync(TimeSpan.FromSeconds(2));
    }

    private static Task<IGame> CreateMatch(IGameManager manager, MatchHistoryStore store, string first, string second) =>
        manager.CreatePersistedGameAsync(first, second, first, second,
            game => store.StartMatchAsync(MatchMapper.ToDto(game.CreateSnapshot()), game.StartedAt));

    private static async Task<MatchDto[]> ReadFrame(StreamReader reader, CancellationToken token)
    {
        while (true)
        {
            var line = await reader.ReadLineAsync(token);
            Assert.NotNull(line);
            if (line.StartsWith("data: "))
                return JsonSerializer.Deserialize<MatchDto[]>(line[6..], new JsonSerializerOptions(JsonSerializerDefaults.Web))!;
        }
    }
}