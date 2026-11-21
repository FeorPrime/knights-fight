using KnightFight.Game.Engine;
using KnightFight.Game.Management;

namespace KnightFight.Api.Infrastructure.Services;

/// <inheritdoc cref="ILobbyMatchService" />
public sealed class LobbyMatchService(
    IOtpSeedsProvider seedsProvider,
    IMatchmaker matchmaker,
    IGameManager gameManager) : ILobbyMatchService
{
    // Two players can press "ready" at the same moment. Without this gate both requests
    // would read the same ready set and create the same fight twice.
    private readonly SemaphoreSlim _gate = new(1, 1);

    public async Task<MatchStartOutcome> TryStartMatchesAsync()
    {
        await _gate.WaitAsync();
        try
        {
            var lobby = await seedsProvider.GetLobbyUsers();

            // A challenger who is already fighting is not eligible for a new match, and their
            // ready flag is cleared so the queue only ever holds challengers who can start.
            var ready = new List<MatchCandidate>(lobby.Count);
            foreach (var user in lobby)
            {
                if (!user.IsReady)
                {
                    continue;
                }

                var candidate = new MatchCandidate(user.Name, user.Name, user.ReadySince ?? user.LastActive);

                if (gameManager.GetGameByChallenger(candidate.Id) is { Status: GameStatus.InProgress })
                {
                    await seedsProvider.SetReady(candidate.Id, false);
                    continue;
                }

                ready.Add(candidate);
            }

            if (ready.Count < 2)
            {
                return new MatchStartOutcome(Array.Empty<StartedMatch>());
            }

            var pairs = matchmaker.PairUp(ready);
            var started = new List<StartedMatch>(pairs.Count);

            foreach (var pair in pairs)
            {
                // The fighter id is the challenger name - the lobby store, the OTP check and
                // the UDP packet all use the name as well.
                var game = gameManager.CreateGame(
                    pair.First.Id,
                    pair.Second.Id,
                    pair.First.Name,
                    pair.Second.Name);

                started.Add(new StartedMatch(
                    game.Id,
                    pair.First.Name,
                    pair.Second.Name,
                    game.Status.ToString(),
                    game.StartedAt));

                // The pair is fighting now - they must not be picked again.
                await seedsProvider.SetReady(pair.First.Id, false);
                await seedsProvider.SetReady(pair.Second.Id, false);
            }

            return new MatchStartOutcome(started);
        }
        finally
        {
            _gate.Release();
        }
    }

    public StartedMatch? FindRunningMatch(string challengerName)
    {
        // The fighter id is the challenger name - the lobby store, the OTP check and
        // the UDP packet all use the name as well.
        var game = gameManager.GetGameByChallenger(challengerName);
        if (game is null || game.Status != GameStatus.InProgress)
        {
            return null;
        }

        var opponent = string.Equals(game.Fighter1.Id, challengerName, StringComparison.OrdinalIgnoreCase)
            ? game.Fighter2.Name
            : string.Equals(game.Fighter2.Id, challengerName, StringComparison.OrdinalIgnoreCase)
                ? game.Fighter1.Name
                : null;

        if (opponent is null)
        {
            return null;
        }

        return new StartedMatch(
            game.Id,
            challengerName,
            opponent,
            game.Status.ToString(),
            game.StartedAt);
    }
}
