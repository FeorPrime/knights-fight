using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using Kf.Sdk;

namespace KnightFight.Bot;

internal sealed record DragonReplay(string Id, DateTimeOffset StartedAt, DragonFrame[] Frames);
internal sealed record DragonFrame(int TurnNumber, MatchState State, DragonEvent[] Events);
internal sealed record DragonEvent(string EventType, string Description, string? SubjectId);

internal sealed class DragonReplaySource(HttpClient http)
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() }
    };

    public async Task RefreshAsync(DragonState state, DragonOpponent opponent, CancellationToken ct)
    {
        if (opponent.Id is null)
        {
            for (int page = 0; ; page++)
            {
                var directory = await ReadAsync<DirectoryPage>($"challenger?page={page}&page_size=100", ct);
                opponent.Id = directory.Items.FirstOrDefault(item =>
                    string.Equals(item.Name, opponent.Name, StringComparison.OrdinalIgnoreCase))?.Id;
                if (opponent.Id is not null) break;
                if (directory.Items.Length == 0 || (page + 1L) * directory.PageSize >= directory.TotalCount)
                    throw new InvalidDataException($"Challenger {opponent.Name} was not found.");
            }
        }

        int missing = 0;
        var visited = new HashSet<string>();
        for (int page = 0; ; page++)
        {
            var stats = await ReadAsync<StatsPage>($"challenger/{opponent.Id}/stats?page={page}", ct);
            foreach (var item in stats.Matches)
            {
                if (item.Result is "In progress" or "Interrupted") continue;
                if (!Guid.TryParse(item.Id, out var id) || id == Guid.Empty || !visited.Add(item.Id)) continue;
                if (!state.Replays.ContainsKey(item.Id))
                {
                    var frames = await ReadAsync<DragonFrame[]>($"match/{item.Id}/history?roster=1", ct);
                    if (frames.Length == 0 || frames[^1].State.Status != "Finished")
                    {
                        missing++;
                        continue;
                    }
                    state.Replays.Add(item.Id, new DragonReplay(item.Id, item.StartedAt, frames));
                }
                opponent.Matches.Add(item.Id);
            }
            if (stats.Matches.Length == 0 || (page + 1L) * stats.PageSize >= stats.TotalMatches) break;
        }
        if (missing > 0) Console.WriteLine($"{opponent.Name}: {missing} incomplete histories will be retried.");
    }

    private async Task<T> ReadAsync<T>(string route, CancellationToken ct)
    {
        for (int attempt = 0; ; attempt++)
        {
            try
            {
                using var response = await http.GetAsync(route, ct);
                if (response.StatusCode == HttpStatusCode.NotFound && typeof(T) == typeof(DragonFrame[]))
                    return (T)(object)Array.Empty<DragonFrame>();
                response.EnsureSuccessStatusCode();
                return await response.Content.ReadFromJsonAsync<T>(Json, ct)
                    ?? throw new InvalidDataException($"Empty response for {route}.");
            }
            catch (HttpRequestException ex) when (attempt < 2 &&
                (ex.StatusCode is null or HttpStatusCode.TooManyRequests || (int)ex.StatusCode >= 500))
            {
                await Task.Delay(TimeSpan.FromSeconds(1 << attempt), ct);
            }
        }
    }

    private sealed record StatsPage(MatchEntry[] Matches, int TotalMatches, int PageSize);
    private sealed record MatchEntry(string Id, DateTimeOffset StartedAt, string Result);
    private sealed record DirectoryPage(DirectoryEntry[] Items, int TotalCount, int PageSize);
    private sealed record DirectoryEntry(long Id, string Name);
}
