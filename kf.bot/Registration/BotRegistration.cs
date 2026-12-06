using System.Security.Cryptography;

namespace KnightFight.Bot;

internal sealed class BotRegistration(BotConfigFile configFile)
{
    public async Task RegisterAsync(
        string path, string name, string? apiUrl, string? udpHost, int? udpPort, CancellationToken ct)
    {
        if (File.Exists(path))
            throw new IOException("Config file already exists.");

        var config = new BotConfig(name, Convert.ToHexString(RandomNumberGenerator.GetBytes(16)),
            apiUrl ?? "http://localhost:5000/api/", udpHost, udpPort ?? 5050);
        var connection = BotConnection.FromConfig(config);
        using var client = connection.Open();

        await configFile.SaveNewAsync(path, config with { UdpHost = connection.UdpHost }, ct);
        ct.ThrowIfCancellationRequested();
        client.CreateChallenger(config.Name, config.Secret);
        Console.WriteLine($"Registered {config.Name}; credentials saved to {path}.");
    }
}
