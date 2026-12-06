namespace KnightFight.Bot;

public record BotConfig(string Name, string Secret, string ApiUrl, string? UdpHost, int UdpPort,
    Strategy Strategy = Strategy.Adaptive);
