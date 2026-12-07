using System.Text.Json.Serialization;

namespace KnightFight.Bot;

public record BotConfig(string Name, string Secret, string ApiUrl, string? UdpHost, int UdpPort,
    Strategy Strategy = Strategy.Adaptive)
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? WeightsPath { get; init; }

    internal string ResolveWeightsPath(string configPath)
    {
        var fullPath = Path.GetFullPath(configPath);
        return string.IsNullOrWhiteSpace(WeightsPath)
            ? Path.ChangeExtension(fullPath, ".weights.sqlite3")
            : Path.GetFullPath(WeightsPath, Path.GetDirectoryName(fullPath)!);
    }
}
