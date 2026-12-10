using Kf.Sdk;

namespace KnightFight.Bot;

internal sealed class BotRunner
{
    public async Task<MatchState?> RunAsync(Client client, BotConfig config, TreeWeightStore? weights, CancellationToken ct,
        string? duelMatchId = null, bool freeForAll = false, Func<MatchState, Command?>? duelDecision = null)
    {
        bool loggedIn = duelMatchId is not null;
        uint sequence = 0;
        string? matchId = duelMatchId;
        int lastTurn = -1;
        BotStrategy? strategy = duelMatchId is null ? null : new BotStrategy(config.Strategy, weights);
        while (!ct.IsCancellationRequested)
        {
            try
            {
                if (!loggedIn)
                {
                    client.Login(config.Name, config.Secret);
                    loggedIn = true;
                }

                if (matchId is null)
                {
                    matchId = freeForAll ? client.JoinFreeForAll().MatchId : FindMatch(client, config.Name);
                    if (string.IsNullOrEmpty(matchId))
                    {
                        matchId = null;
                        await Task.Delay(1000, ct);
                        continue;
                    }
                    strategy = new BotStrategy(config.Strategy, weights);
                    lastTurn = -1;
                    Console.WriteLine($"Playing match {matchId} using {config.Strategy}.");
                }

                ct.ThrowIfCancellationRequested();
                var state = freeForAll ? client.MatchRoster(matchId) : client.MatchState(matchId);
                if (!BotStrategy.IsInProgress(state))
                {
                    if (!freeForAll) strategy!.CompleteMatch(state, config.Name);
                    Console.WriteLine($"Match {matchId} finished.");
                    if (duelMatchId is not null) return state;
                    matchId = null;
                    continue;
                }

                if (state.TurnNumber > lastTurn)
                {
                    var decision = freeForAll ? TurnSimulator.ChooseFreeForAll(state, config.Name, config.Strategy)
                        : duelDecision is not null ? duelDecision(state) : strategy!.Choose(state, config.Name);
                    if (decision is { } command)
                    {
                        client.SendCommand(command, sequence++);
                        Console.WriteLine($"Turn {state.TurnNumber}, chose {command}.");
                    }
                    if (!freeForAll) strategy!.RecordDecision();
                    lastTurn = state.TurnNumber;
                }
                await Task.Delay(150, ct);
            }
            catch (SdkException ex) when (ex.HttpStatus == 408)
            {
                continue;
            }
            catch (SdkException ex) when (freeForAll && ex.HttpStatus == 409)
            {
                await Task.Delay(1000, ct);
            }
            catch (SdkException ex) when (loggedIn && (ex.HttpStatus is 401 or 404))
            {
                if (matchId is not null && ex.HttpStatus == 404)
                {
                    if (duelMatchId is not null) throw;
                    matchId = null;
                }
                else
                    loggedIn = false;
                await Task.Delay(1000, ct);
            }
            catch (SdkException ex) when (ex.Code is SdkErrorCode.Transport or SdkErrorCode.Timeout || ex.HttpStatus >= 500)
            {
                Console.Error.WriteLine($"Connection error: {ex.Message}; retrying.");
                await Task.Delay(2000, ct);
            }
        }
        return null;
    }

    private static string? FindMatch(Client client, string name)
    {
        try
        {
            return client.LobbyJoin().MatchId;
        }
        catch (SdkException ex) when (ex.Code == SdkErrorCode.Conflict)
        {
            return client.LobbyStatus().Players
                .FirstOrDefault(player => string.Equals(player.Name, name, StringComparison.OrdinalIgnoreCase))?.MatchId;
        }
    }
}
