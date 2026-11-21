using KnightFight.Api.Infrastructure.Services;
using KnightFight.Api.Models.Responses;
using Xunit;

namespace KnightFight.Api.Tests.Infrastructure.Services;

public class MatchEventBrokerTests
{
    /// <summary>
    /// Every read is bounded: a broker that never delivers has to fail the test, not hang it.
    /// </summary>
    private static readonly TimeSpan ReadTimeout = TimeSpan.FromSeconds(5);

    private static MatchEventFrameDto Frame(string matchId, int turn) => new(
        matchId,
        "turn",
        turn,
        Array.Empty<MatchEventDto>(),
        new MatchStateDto(
            matchId,
            "InProgress",
            "None",
            turn,
            new PositionDto(0, 0),
            new PositionDto(19, 19),
            null!,
            null!,
            Array.Empty<BonusStateDto>()));

    [Fact]
    public async Task Subscribe_DeliversOnlyTheFramesOfThatMatch()
    {
        var broker = new MatchEventBroker();
        var forA = broker.Subscribe("match-a", CancellationToken.None);
        var forB = broker.Subscribe("match-b", CancellationToken.None);

        await broker.PublishAsync(Frame("match-b", 1));
        await broker.PublishAsync(Frame("match-a", 2));

        await using var enumeratorA = forA.GetAsyncEnumerator();
        Assert.True(await enumeratorA.MoveNextAsync().AsTask().WaitAsync(ReadTimeout));
        Assert.Equal("match-a", enumeratorA.Current.MatchId);
        Assert.Equal(2, enumeratorA.Current.TurnNumber);

        // The other subscriber gets its own match and nothing else.
        await using var enumeratorB = forB.GetAsyncEnumerator();
        Assert.True(await enumeratorB.MoveNextAsync().AsTask().WaitAsync(ReadTimeout));
        Assert.Equal("match-b", enumeratorB.Current.MatchId);
        Assert.Equal(1, enumeratorB.Current.TurnNumber);
    }

    [Fact]
    public async Task Subscribe_DropsTheOldestFrameWhenTheSubscriberIsSlow()
    {
        var broker = new MatchEventBroker();
        var frames = broker.Subscribe("match-a", CancellationToken.None);

        // The channel holds 100 frames; the publisher never blocks.
        for (var turn = 0; turn < 150; turn++)
        {
            await broker.PublishAsync(Frame("match-a", turn));
        }

        // The first 50 frames were dropped - the newest ones survive.
        var received = new List<int>();
        await using var enumerator = frames.GetAsyncEnumerator();
        while (received.Count < 100 && await enumerator.MoveNextAsync().AsTask().WaitAsync(ReadTimeout))
        {
            received.Add(enumerator.Current.TurnNumber);
        }

        Assert.Equal(100, received.Count);
        Assert.Equal(50, received[0]);
        Assert.Equal(149, received[^1]);
    }

    [Fact]
    public async Task PublishAsync_WithoutSubscribers_KeepsTheFrameForNobody()
    {
        var broker = new MatchEventBroker();

        // Nobody is listening yet, so this frame is dropped.
        await broker.PublishAsync(Frame("match-a", 1));

        var frames = broker.Subscribe("match-a", CancellationToken.None);
        await broker.PublishAsync(Frame("match-a", 2));

        await using var enumerator = frames.GetAsyncEnumerator();
        Assert.True(await enumerator.MoveNextAsync().AsTask().WaitAsync(ReadTimeout));

        // The frame published before the subscription is not delivered.
        Assert.Equal(2, enumerator.Current.TurnNumber);
    }

    [Fact]
    public async Task Subscribe_AfterTheEnumeratorIsDisposed_ReleasesTheSubscription()
    {
        var broker = new MatchEventBroker();
        var frames = broker.Subscribe("match-a", CancellationToken.None);
        await broker.PublishAsync(Frame("match-a", 1));

        await using (var enumerator = frames.GetAsyncEnumerator())
        {
            Assert.True(await enumerator.MoveNextAsync().AsTask().WaitAsync(ReadTimeout));
        }

        // The subscription and the group that held it are both gone.
        Assert.Equal(0, broker.ActiveSubscriberCount);
        Assert.Equal(0, broker.SubscriberGroupCount);
    }

    [Fact]
    public async Task Subscribe_WhenTheTokenIsCancelled_ReleasesTheSubscriptionThatWasNeverEnumerated()
    {
        var broker = new MatchEventBroker();
        using var cts = new CancellationTokenSource();

        // A client that disconnects before the first frame is read: the subscription
        // was registered, but its enumerable is never enumerated.
        broker.Subscribe("match-a", cts.Token);
        Assert.Equal(1, broker.ActiveSubscriberCount);

        await cts.CancelAsync();

        Assert.Equal(0, broker.ActiveSubscriberCount);
        Assert.Equal(0, broker.SubscriberGroupCount);
    }

    [Fact]
    public async Task Subscribe_TwoSubscribersOfTheSameMatch_KeepTheGroupUntilTheLastOneLeaves()
    {
        var broker = new MatchEventBroker();
        var first = broker.Subscribe("match-a", CancellationToken.None);
        var second = broker.Subscribe("match-a", CancellationToken.None);

        Assert.Equal(2, broker.ActiveSubscriberCount);
        Assert.Equal(1, broker.SubscriberGroupCount);

        await using (var enumerator = first.GetAsyncEnumerator())
        {
            await broker.PublishAsync(Frame("match-a", 1));
            Assert.True(await enumerator.MoveNextAsync().AsTask().WaitAsync(ReadTimeout));
        }

        // One subscriber left, so the group stays for the other one.
        Assert.Equal(1, broker.ActiveSubscriberCount);
        Assert.Equal(1, broker.SubscriberGroupCount);

        // The survivor keeps receiving the frames of the match, the ones it missed
        // while it was not reading included.
        await using var secondEnumerator = second.GetAsyncEnumerator();
        Assert.True(await secondEnumerator.MoveNextAsync().AsTask().WaitAsync(ReadTimeout));
        Assert.Equal(1, secondEnumerator.Current.TurnNumber);

        await broker.PublishAsync(Frame("match-a", 2));
        Assert.True(await secondEnumerator.MoveNextAsync().AsTask().WaitAsync(ReadTimeout));
        Assert.Equal(2, secondEnumerator.Current.TurnNumber);
    }
}
