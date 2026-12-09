using KnightFight.Api.Models.Mappers;
using KnightFight.Api.Models.Responses;
using KnightFight.Game.Engine;

namespace KnightFight.Api.Infrastructure.Services;

public sealed partial class LobbyMatchService
{
    private readonly Dictionary<Guid, OpenDuelResponse> _openDuels = [];
    private readonly Dictionary<string, (Guid DuelId, StartedMatch Match)> _acceptedDuels = new(StringComparer.OrdinalIgnoreCase);

    private bool HasOpenDuel(string name) => _openDuels.Values.Any(duel => SamePlayer(duel.Challenger, name));
    private static bool SamePlayer(string first, string second) => StringComparer.OrdinalIgnoreCase.Equals(first, second);

    private async Task<IReadOnlyList<LobbyUserDto>> ReadSessionsAsync()
    {
        var users = await seedsProvider.GetLobbyUsers();
        var names = users.Select(user => user.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var name in _ffaQueue.Keys.Where(name => !names.Contains(name)).ToArray()) _ffaQueue.Remove(name);
        foreach (var name in _ffaAssignments.Keys.Where(name => !names.Contains(name)).ToArray()) _ffaAssignments.Remove(name);
        foreach (var id in _openDuels.Where(entry => !names.Contains(entry.Value.Challenger)).Select(entry => entry.Key).ToArray())
            _openDuels.Remove(id);
        foreach (var name in _acceptedDuels.Keys.Where(name => !names.Contains(name)).ToArray())
            _acceptedDuels.Remove(name);
        return users;
    }

    public async Task<int> SetRankedReadyAsync(string name, bool ready)
    {
        await _gate.WaitAsync();
        try
        {
            await ReadSessionsAsync();
            if (ready && (FindRunningMatch(name) is not null || HasOpenDuel(name) || _ffaQueue.ContainsKey(name)))
                return StatusCodes.Status409Conflict;
            return (await seedsProvider.SetReady(name, ready)).IsError
                ? StatusCodes.Status404NotFound : StatusCodes.Status200OK;
        }
        finally { _gate.Release(); }
    }

    public async Task<OpenDuelResponse[]> ListDuelsAsync()
    {
        await _gate.WaitAsync();
        try
        {
            await ReadSessionsAsync();
            return _openDuels.Values.OrderBy(duel => duel.OpenedAt).ThenBy(duel => duel.Id).ToArray();
        }
        finally { _gate.Release(); }
    }

    public async Task<(int Status, OpenDuelResponse? Duel)> OpenDuelAsync(string name)
    {
        await _gate.WaitAsync();
        try
        {
            var user = (await ReadSessionsAsync()).FirstOrDefault(user => SamePlayer(user.Name, name));
            if (user is null || (await seedsProvider.Touch(user.Name)).IsError) return (404, null);
            if (user.IsReady || _ffaQueue.ContainsKey(user.Name) || FindRunningMatch(user.Name) is not null) return (409, null);
            var duel = _openDuels.Values.FirstOrDefault(duel => SamePlayer(duel.Challenger, user.Name));
            if (duel is not null) return (200, duel);
            duel = new OpenDuelResponse(Guid.NewGuid(), user.Name, _timeProvider.GetUtcNow().UtcDateTime);
            _openDuels.Add(duel.Id, duel);
            _acceptedDuels.Remove(user.Name);
            return (200, duel);
        }
        finally { _gate.Release(); }
    }

    public async Task<(int Status, StartedMatch? Match)> WaitForDuelAsync(string name, Guid id)
    {
        await _gate.WaitAsync();
        try
        {
            await ReadSessionsAsync();
            if (_acceptedDuels.TryGetValue(name, out var accepted) && accepted.DuelId == id)
                return (200, accepted.Match);
            if (!_openDuels.TryGetValue(id, out var duel) || !SamePlayer(duel.Challenger, name)) return (404, null);
            return (await seedsProvider.Touch(duel.Challenger)).IsError ? (404, null) : (202, null);
        }
        finally { _gate.Release(); }
    }

    public async Task<(int Status, StartedMatch? Match)> JoinDuelAsync(string name, Guid id)
    {
        await _gate.WaitAsync();
        try
        {
            var users = await ReadSessionsAsync();
            if (!_openDuels.TryGetValue(id, out var duel)) return (404, null);
            var user = users.FirstOrDefault(user => SamePlayer(user.Name, name));
            if (user is null || (await seedsProvider.Touch(user.Name)).IsError) return (404, null);
            var host = users.First(user => SamePlayer(user.Name, duel.Challenger));
            var now = _timeProvider.GetUtcNow().UtcDateTime;
            if (user.IsReady || host.IsReady || _ffaQueue.ContainsKey(user.Name) || _ffaQueue.ContainsKey(host.Name) ||
                HasOpenDuel(user.Name) || !CanStart(user.Name) || !CanStart(host.Name))
                return (409, null);
            if ((await seedsProvider.Get(host.Name)).IsError) return (404, null);

            var game = await gameManager.CreatePersistedGameAsync(host.Name, user.Name, host.Name, user.Name,
                game => history?.StartMatchAsync(MatchMapper.ToDto(game.CreateSnapshot()), game.StartedAt, isUnranked: true, rateDuel: true)
                    ?? Task.CompletedTask);
            var started = new StartedMatch(game.Id, host.Name, user.Name, nameof(GameStatus.InProgress), game.StartedAt);
            _acceptedDuels[host.Name] = (id, started);
            _openDuels.Remove(id);
            return (200, started);

            bool CanStart(string challenger) => FindRunningMatch(challenger) is null &&
                !gameManager.GetGamesByChallenger(challenger).Any(game => game.RematchEligibleAt(challenger) > now);
        }
        finally { _gate.Release(); }
    }
}
