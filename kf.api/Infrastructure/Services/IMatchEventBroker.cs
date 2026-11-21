using System.Collections.Concurrent;
using System.Runtime.CompilerServices;
using System.Threading.Channels;
using KnightFight.Api.Models.Responses;

namespace KnightFight.Api.Infrastructure.Services;

/// <summary>
/// Hands the resolved turns of a match to whoever is watching it.
/// </summary>
public interface IMatchEventBroker
{
    /// <summary>
    /// Publishes one resolved turn to the subscribers of that match.
    /// </summary>
    ValueTask PublishAsync(MatchEventFrameDto frame, CancellationToken cancellationToken = default);

    /// <summary>
    /// Subscribes to the turns of one match. The subscription is registered before this
    /// method returns, so a frame published right after it is not lost. It is released
    /// when the enumerable is disposed or when the given token is cancelled.
    /// </summary>
    IAsyncEnumerable<MatchEventFrameDto> Subscribe(string matchId, CancellationToken cancellationToken);
}

public sealed class MatchEventBroker : IMatchEventBroker
{
    private const int ChannelCapacity = 100;

    // One channel per subscriber, grouped by the match it belongs to: publishing a
    // frame only touches the subscribers of that one match.
    private readonly ConcurrentDictionary<string, ConcurrentDictionary<Guid, Channel<MatchEventFrameDto>>> _subscribers =
        new(StringComparer.OrdinalIgnoreCase);

    // Guards the lifetime of the per-match groups: a group is filled and dropped under
    // this lock, so a subscriber can never end up in a group that has already been
    // removed from the outer dictionary.
    private readonly object _groupsGate = new();

    public ValueTask PublishAsync(MatchEventFrameDto frame, CancellationToken cancellationToken = default)
    {
        if (_subscribers.TryGetValue(frame.MatchId, out var forMatch))
        {
            foreach (var channel in forMatch.Values)
            {
                // A slow subscriber must never hold up the turn clock.
                channel.Writer.TryWrite(frame);
            }
        }

        return ValueTask.CompletedTask;
    }

    public IAsyncEnumerable<MatchEventFrameDto> Subscribe(string matchId, CancellationToken cancellationToken)
    {
        var subscriberId = Guid.NewGuid();
        var channel = Channel.CreateBounded<MatchEventFrameDto>(new BoundedChannelOptions(ChannelCapacity)
        {
            FullMode = BoundedChannelFullMode.DropOldest,
            SingleReader = true,
            SingleWriter = false
        });

        ConcurrentDictionary<Guid, Channel<MatchEventFrameDto>> forMatch;
        lock (_groupsGate)
        {
            forMatch = _subscribers.GetOrAdd(
                matchId,
                _ => new ConcurrentDictionary<Guid, Channel<MatchEventFrameDto>>());
            forMatch[subscriberId] = channel;
        }

        // The subscription is released when the caller cancels - even when the returned
        // enumerable is never enumerated, which is what a client that disconnects before
        // the first frame leaves behind.
        var registration = cancellationToken.Register(() => Release(matchId, forMatch, subscriberId, channel));

        return ReadAsync(matchId, forMatch, subscriberId, channel, registration, cancellationToken);
    }

    private async IAsyncEnumerable<MatchEventFrameDto> ReadAsync(
        string matchId,
        ConcurrentDictionary<Guid, Channel<MatchEventFrameDto>> forMatch,
        Guid subscriberId,
        Channel<MatchEventFrameDto> channel,
        CancellationTokenRegistration registration,
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        try
        {
            while (await channel.Reader.WaitToReadAsync(cancellationToken))
            {
                while (channel.Reader.TryRead(out var frame))
                {
                    yield return frame;
                }
            }
        }
        finally
        {
            registration.Dispose();
            Release(matchId, forMatch, subscriberId, channel);
        }
    }

    /// <summary>
    /// Drops the subscription and closes its channel. Safe to call more than once.
    /// </summary>
    private void Release(
        string matchId,
        ConcurrentDictionary<Guid, Channel<MatchEventFrameDto>> forMatch,
        Guid subscriberId,
        Channel<MatchEventFrameDto> channel)
    {
        lock (_groupsGate)
        {
            forMatch.TryRemove(subscriberId, out _);

            if (forMatch.IsEmpty)
            {
                // The last subscriber of the match is gone, so the group goes too - an
                // empty group per match id would pile up for the life of the process.
                // Key and value together: a group that has already been replaced must
                // not be removed.
                ((ICollection<KeyValuePair<string, ConcurrentDictionary<Guid, Channel<MatchEventFrameDto>>>>)_subscribers)
                    .Remove(new KeyValuePair<string, ConcurrentDictionary<Guid, Channel<MatchEventFrameDto>>>(matchId, forMatch));
            }
        }

        channel.Writer.TryComplete();
    }

    /// <summary>
    /// The number of live subscriptions. Used by the tests to prove that a released
    /// subscription is really gone.
    /// </summary>
    internal int ActiveSubscriberCount => _subscribers.Values.Sum(group => group.Count);

    /// <summary>
    /// The number of match groups that still hold subscribers. Used by the tests to
    /// prove that an empty group is dropped.
    /// </summary>
    internal int SubscriberGroupCount => _subscribers.Count;
}
