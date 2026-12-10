using System.Text.Json;
using Kf.Sdk;

namespace KnightFight.Bot;

internal sealed class DragonDuelRunner(TimeProvider clock)
{
    private static readonly (string Name, long Id)[] Initial = [("Olzhiro4ka", 1), ("EE_nota", 2)];

    public async Task RunAsync(BotConfig config, string path, bool trainOnly, bool adopt, CancellationToken ct)
    {
        using var store = new DragonStateStore(path, config);
        var state = store.State;
        foreach (var (name, id) in Initial) state.Opponent(name).Id = id;
        using var http = new HttpClient { BaseAddress = new Uri(config.ApiUrl.TrimEnd('/') + "/"),
            Timeout = TimeSpan.FromSeconds(15) };
        var source = new DragonReplaySource(http);
        var retries = new Dictionary<string, DateTimeOffset>();
        bool Ready() => Initial.All(target => state.Opponent(target.Name).Policy is not null);

        async Task RefreshAsync()
        {
            foreach (var opponent in state.Opponents.Values)
            {
                var now = clock.GetUtcNow();
                if (retries.GetValueOrDefault(opponent.Name) > now ||
                    (!opponent.Due && opponent.RefreshedAt is { } last && now - last < TimeSpan.FromDays(1)))
                    continue;
                try
                {
                    int cached = opponent.Matches.Count;
                    await source.RefreshAsync(state, opponent, ct);
                    if (trainOnly || opponent.Due || opponent.RefreshedAt is null || opponent.Matches.Count != cached)
                        opponent.Policy = DragonTrainer.Evaluate(state, opponent, ct) ?? opponent.Policy;
                    opponent.RefreshedAt = clock.GetUtcNow();
                    opponent.Due = false;
                    retries.Remove(opponent.Name);
                }
                catch (Exception ex) when (!ct.IsCancellationRequested && ex is
                    (HttpRequestException or JsonException or InvalidDataException or OperationCanceledException))
                {
                    retries[opponent.Name] = clock.GetUtcNow().AddMinutes(5);
                    Console.Error.WriteLine($"{opponent.Name}: {ex.Message} Retry at {retries[opponent.Name]:O}.");
                }
                store.Save();
            }
        }

        if (trainOnly)
        {
            foreach (var opponent in state.Opponents.Values) opponent.Due = true;
            await RefreshAsync();
            Console.WriteLine(Ready() ? "Both startup counters passed." : "Startup counters are still pending.");
            return;
        }
        if (state.Duel is null && state.OfferId is null)
        {
            while (!Ready())
            {
                await RefreshAsync();
                if (Ready()) break;
                Console.WriteLine("Dragon is waiting for validated counters. Checking again in five minutes.");
                await Task.Delay(TimeSpan.FromMinutes(5), clock, ct);
            }
        }

        using var client = adopt
            ? await BotProgram.OpenOrAdoptAsync(config, ct)
            : BotConnection.FromConfig(config).OpenForRun(config);
        bool authenticated = false;
        while (!ct.IsCancellationRequested)
        {
            try
            {
                if (!authenticated)
                {
                    client.Login(config.Name, config.Secret);
                    authenticated = true;
                }
                if (state.Duel is null)
                {
                    await RefreshAsync();
                    if (state.OfferId is null)
                    {
                        var existing = client.ListDuels().FirstOrDefault(offer =>
                            string.Equals(offer.Challenger, config.Name, StringComparison.OrdinalIgnoreCase));
                        state.OfferId = existing?.Id ?? client.OpenDuel().Id;
                        store.Save();
                        Console.WriteLine($"Dragon is waiting on duel {state.OfferId}.");
                    }
                    var joined = client.WaitForDuel(state.OfferId);
                    SetDuel(joined.MatchId, joined.Opponent);
                }

                var duel = state.Duel!;
                Func<MatchState, Command?>? choose = null;
                if (duel.Policy is { } policy)
                {
                    var model = DragonTrainer.Fit(policy.Training.Select(id => state.Replays[id]), duel.Opponent);
                    choose = match => DragonTrainer.Side(match, config.Name) is { } first
                        ? DragonTrainer.Choose(match, first, model, policy.Parameters) : null;
                }
                var result = await new BotRunner().RunAsync(client,
                    config with { Strategy = duel.Basic ?? Strategy.Duel }, null, ct, duel.Id, duelDecision: choose);
                if (result is null) return;
                if (DragonTrainer.Side(result, config.Name) is { } slot &&
                    DragonTrainer.Points(result, slot) is { } points)
                    state.Record(duel.Id, duel.Opponent, duel.Basic, points);
                else
                    Console.Error.WriteLine($"Duel {duel.Id} ended without a recognized result.");
                state.Duel = null;
                store.Save();
            }
            catch (SdkException ex) when (ex.HttpStatus == 408)
            {
                await Task.Delay(TimeSpan.FromSeconds(1), clock, ct);
            }
            catch (SdkException ex) when (ex.HttpStatus is 401 or 404 or 409 ||
                ex.Code is SdkErrorCode.Transport or SdkErrorCode.Timeout || ex.HttpStatus >= 500)
            {
                if (ex.HttpStatus is 401 or 404) authenticated = false;
                if (ex.HttpStatus == 404 && state.Duel is not null)
                {
                    Console.Error.WriteLine($"The server no longer has duel match {state.Duel.Id}.");
                    state.Duel = null;
                    store.Save();
                }
                else if (ex.HttpStatus is 404 or 409 && state.Duel is null)
                {
                    var player = client.LobbyStatus().Players.FirstOrDefault(entry =>
                        string.Equals(entry.Name, config.Name, StringComparison.OrdinalIgnoreCase));
                    if (player is { MatchId.Length: > 0, Opponent.Length: > 0 })
                        SetDuel(player.MatchId, player.Opponent);
                    else if (ex.HttpStatus == 404)
                    {
                        state.OfferId = null;
                        store.Save();
                    }
                }
                await Task.Delay(TimeSpan.FromSeconds(2), clock, ct);
            }
        }

        void SetDuel(string id, string name)
        {
            if (string.IsNullOrWhiteSpace(id) || string.IsNullOrWhiteSpace(name))
                throw new InvalidDataException("The duel response did not identify a match and opponent.");
            var policy = state.Opponent(name).Policy;
            state.Duel = new DragonDuel(id, name, policy is null ? state.SelectBasic(Random.Shared) : null, policy);
            state.OfferId = null;
            store.Save();
        }
    }
}
