using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text.Json;
using KnightFight.Bot;

return await BotProgram.RunAsync(args);

namespace KnightFight.Bot
{
    public record BotConfig(string Name, string Secret, string ApiUrl, string UdpHost, int UdpPort);

    public static class BotProgram
    {
        private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web) { WriteIndented = true };

        public static async Task<int> RunAsync(string[] args)
        {
            if (args.Length < 2 || (args[0] != "create" && args[0] != "run"))
            {
                Console.Error.WriteLine("Usage: kf.bot create <config.json> <name> [--api URL] [--udp-port PORT] | run <config.json> [--api URL] [--udp-port PORT]");
                return 1;
            }

            using var stop = new CancellationTokenSource();
            Console.CancelKeyPress += (_, e) => { e.Cancel = true; stop.Cancel(); };
            try
            {
                var create = args[0] == "create";
                if (create && (args.Length < 3 || args[2].StartsWith("--"))) throw new ArgumentException("A challenger name is required.");
                var api = (string?)null;
                int? port = null;
                for (var i = create ? 3 : 2; i < args.Length; i++)
                {
                    if (i + 1 >= args.Length) throw new ArgumentException($"Missing value for {args[i]}.");
                    switch (args[i++])
                    {
                        case "--api": api = args[i]; break;
                        case "--udp-port": port = int.Parse(args[i]); break;
                        default: throw new ArgumentException($"Unknown option {args[i - 1]}.");
                    }
                }

                var path = args[1];
                BotConfig config;
                if (create)
                {
                    if (File.Exists(path)) throw new IOException("Config file already exists.");
                    config = new BotConfig(args[2], Convert.ToHexString(RandomNumberGenerator.GetBytes(16)), api ?? "http://localhost:5000/api/", "127.0.0.1", port ?? 5050);
                }
                else
                {
                    config = JsonSerializer.Deserialize<BotConfig>(await File.ReadAllTextAsync(path, stop.Token), JsonOptions)
                             ?? throw new InvalidDataException("Invalid bot config.");
                    config = config with { ApiUrl = api ?? config.ApiUrl, UdpPort = port ?? config.UdpPort };
                }
                if (string.IsNullOrWhiteSpace(config.Name) || string.IsNullOrWhiteSpace(config.Secret) || config.UdpPort is < 1 or > 65535)
                    throw new ArgumentException("Config must contain a name, secret, and valid UDP port.");
                var baseUri = new Uri(config.ApiUrl.TrimEnd('/') + "/", UriKind.Absolute);
                if (baseUri.Scheme != Uri.UriSchemeHttp && baseUri.Scheme != Uri.UriSchemeHttps) throw new ArgumentException("API URL must use HTTP or HTTPS.");
                using var http = new HttpClient { BaseAddress = baseUri, Timeout = TimeSpan.FromSeconds(90) };
                var auth = new AuthClient(http);
                if (create)
                {
                    // Reserve the file before registering so an existing config cannot be overwritten.
                    var options = new FileStreamOptions { Mode = FileMode.CreateNew, Access = FileAccess.Write, Share = FileShare.None, Options = FileOptions.Asynchronous };
                    if (!OperatingSystem.IsWindows()) options.UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite;
                    await using (var file = new FileStream(path, options))
                    {
                        await JsonSerializer.SerializeAsync(file, config, JsonOptions, stop.Token);
                    }
                    await auth.RegisterAsync(config.Name, config.Secret, stop.Token);
                    Console.WriteLine($"Registered {config.Name}; credentials saved to {path}.");
                    return 0;
                }
                await RunBotAsync(http, auth, config, baseUri.Host, stop.Token);
                return 0;
            }
            catch (OperationCanceledException) when (stop.IsCancellationRequested) { return 0; }
            catch (Exception ex) { Console.Error.WriteLine(ex.Message); return 1; }
        }

        private static async Task RunBotAsync(HttpClient http, AuthClient auth, BotConfig config, string host, CancellationToken ct)
        {
            BotSession? session = null;
            using var udp = new UdpClient();
            uint sequence = 0;
            while (!ct.IsCancellationRequested)
            {
                try
                {
                    session ??= await auth.LoginAsync(config.Name, config.Secret, ct);
                    using var request = new HttpRequestMessage(HttpMethod.Post, "lobby");
                    request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", session.Jwt);
                    request.Content = JsonContent.Create(new { challengerName = config.Name, isReady = true });
                    using var response = await http.SendAsync(request, ct);
                    if (response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.NotFound)
                    {
                        session = null;
                        continue;
                    }
                    if (response.StatusCode == HttpStatusCode.RequestTimeout) continue;
                    string? matchId;
                    if (response.StatusCode == HttpStatusCode.Conflict)
                    {
                        var lobby = await http.GetFromJsonAsync<LobbyStatus>("lobby/status", ct);
                        matchId = lobby?.Players.FirstOrDefault(p => string.Equals(p.Name, config.Name, StringComparison.OrdinalIgnoreCase))?.MatchId;
                        if (matchId is null) { session = null; await Task.Delay(1000, ct); continue; }
                    }
                    else
                    {
                        response.EnsureSuccessStatusCode();
                        matchId = (await response.Content.ReadFromJsonAsync<LobbyResponse>(ct))?.MatchId;
                    }
                    if (matchId is null) { await Task.Delay(1000, ct); continue; }
                    Console.WriteLine($"Playing match {matchId}.");
                    var lastTurn = -1;
                    while (true)
                    {
                        var state = await http.GetFromJsonAsync<MatchState>($"match/{Uri.EscapeDataString(matchId)}/state", ct)
                                    ?? throw new InvalidDataException("Empty match state.");
                        if (!string.Equals(state.Status, "InProgress", StringComparison.OrdinalIgnoreCase)) break;
                        if (state.TurnNumber != lastTurn)
                        {
                            var command = BotStrategy.Choose(state, config.Name);
                            Console.WriteLine("Turn {0}, choose: {1}",state.TurnNumber, command);
                            if (command is not null)
                            {
                                var packet = JsonSerializer.SerializeToUtf8Bytes(new { v = 1, seq = sequence++, ts = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(), n = config.Name, otp = BotStrategy.GenerateOtp(session.OtpSeed, DateTimeOffset.UtcNow), cmd = command });
                                await udp.SendAsync(packet, packet.Length, config.UdpHost, config.UdpPort);
                            }
                            lastTurn = state.TurnNumber;
                        }
                        await Task.Delay(150, ct);
                    }
                    Console.WriteLine($"Match {matchId} finished.");
                }
                catch (Exception ex) when (ex is HttpRequestException or SocketException or IOException or TaskCanceledException && !ct.IsCancellationRequested)
                {
                    Console.Error.WriteLine($"Connection error: {ex.Message}; retrying.");
                    await Task.Delay(2000, ct);
                }
            }
        }

        private record LobbyResponse(string? MatchId);
        private record LobbyStatus(LobbyPlayer[] Players);
        private record LobbyPlayer(string Name, string? MatchId);
    }
}