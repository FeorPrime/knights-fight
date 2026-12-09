using KnightFight.Api.Models.Mappers;
using KnightFight.Game.Engine;

namespace KnightFight.Api.Infrastructure.Services;

public sealed partial class LobbyMatchService
{
    private readonly Dictionary<string, (Guid Id, DateTime Since)> _ffaQueue = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, (Guid Ticket, StartedMatch Match)> _ffaAssignments = new(StringComparer.OrdinalIgnoreCase);

    public async Task<string[]> ReadFreeForAllQueueAsync()
    {
        await _gate.WaitAsync();
        try
        {
            await ReadSessionsAsync();
            return OrderedFreeForAllQueue().ToArray();
        }
        finally { _gate.Release(); }
    }

    private IEnumerable<string> OrderedFreeForAllQueue() => _ffaQueue.OrderBy(entry => entry.Value.Since)
        .ThenBy(entry => entry.Key, StringComparer.OrdinalIgnoreCase).Select(entry => entry.Key);

    public async Task<(int Status, Guid? Ticket, StartedMatch? Match)> QueueFreeForAllAsync(
        string name, bool ready, bool enabled, Guid? ticket = null)
    {
        await _gate.WaitAsync();
        try
        {
            var user = (await ReadSessionsAsync()).FirstOrDefault(user => SamePlayer(user.Name, name));
            if (user is null || (await seedsProvider.Touch(user.Name)).IsError) return (404, null, null);
            name = user.Name;
            if (!ready)
            {
                _ffaQueue.Remove(name);
                return (200, null, null);
            }

            if (_ffaAssignments.TryGetValue(name, out var assigned) &&
                (ticket == assigned.Ticket || (ticket is null && FindRunningMatch(name)?.Id == assigned.Match.Id)))
                return (200, assigned.Ticket, assigned.Match);
            if (ticket is not null && (!_ffaQueue.TryGetValue(name, out var queued) || queued.Id != ticket))
                return (409, null, null);
            if (!enabled) return (503, null, null);
            if (user.IsReady || HasOpenDuel(name) || FindRunningMatch(name) is not null) return (409, null, null);

            var now = _timeProvider.GetUtcNow().UtcDateTime;
            _ffaQueue.TryAdd(name, (Guid.NewGuid(), now));
            var ownTicket = _ffaQueue[name].Id;
            var eligible = OrderedFreeForAllQueue().Where(candidate => FindRunningMatch(candidate) is null &&
                !gameManager.GetGamesByChallenger(candidate).Any(game => game.RematchEligibleAt(candidate) > now)).ToArray();
            foreach (var group in eligible.Chunk(4).Where(group => group.Length == 4))
            {
                var game = await gameManager.CreatePersistedGameAsync(group.Select(candidate => new FighterEntry(candidate)).ToArray(),
                    game => history?.StartMatchAsync(MatchMapper.ToDto(game.CreateSnapshot()), game.StartedAt) ?? Task.CompletedTask);
                var match = FreeForAllMatch(game);
                foreach (var candidate in group)
                {
                    _ffaAssignments[candidate] = (_ffaQueue[candidate].Id, match);
                    _ffaQueue.Remove(candidate);
                }
            }
            return _ffaAssignments.TryGetValue(name, out assigned) && assigned.Ticket == ownTicket
                ? (200, ownTicket, assigned.Match) : (202, ownTicket, null);
        }
        finally { _gate.Release(); }
    }

    private static StartedMatch FreeForAllMatch(IGame game) => new(game.Id, game.Fighter1.Name, game.Fighter2.Name,
        nameof(GameStatus.InProgress), game.StartedAt, game.Fighters.Select(fighter => fighter.Name).ToArray());
}
