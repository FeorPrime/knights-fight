using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Kf.Sdk;
using KnightFight.Bot;

return await BotProgram.RunAsync(args);

namespace KnightFight.Bot
{
    public record BotConfig(string Name, string Secret, string ApiUrl, string? UdpHost, int UdpPort, Strategy Strategy = Strategy.Duel);

    public static class BotProgram
    {
        private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
        {
            WriteIndented = true,
            Converters = { new JsonStringEnumConverter<Strategy>(JsonNamingPolicy.CamelCase, allowIntegerValues: false) }
        };

        public static async Task<int> RunAsync(string[] args)
        {
            if (args.Length < 2 || (args[0] != "create" && args[0] != "run"))
            {
                Console.Error.WriteLine("Usage: kf.bot create <config.json> <name> [--api URL] [--udp-host HOST] [--udp-port PORT] | run <config.json> [--api URL] [--udp-host HOST] [--udp-port PORT]");
                return 1;
            }

            using var stop = new CancellationTokenSource();
            ConsoleCancelEventHandler cancel = (_, e) => { e.Cancel = true; stop.Cancel(); };
            Console.CancelKeyPress += cancel;
            try
            {
                var create = args[0] == "create";
                if (create && (args.Length < 3 || args[2].StartsWith("--"))) throw new ArgumentException("A challenger name is required.");
                var api = (string?)null;
                string? udpHost = null;
                int? port = null;
                for (var i = create ? 3 : 2; i < args.Length; i++)
                {
                    if (i + 1 >= args.Length) throw new ArgumentException($"Missing value for {args[i]}.");
                    switch (args[i++])
                    {
                        case "--api": api = args[i]; break;
                        case "--udp-host": udpHost = args[i]; break;
                        case "--udp-port": port = int.Parse(args[i]); break;
                        default: throw new ArgumentException($"Unknown option {args[i - 1]}.");
                    }
                }

                var path = args[1];
                BotConfig config;
                if (create)
                {
                    if (File.Exists(path)) throw new IOException("Config file already exists.");
                    config = new BotConfig(args[2], Convert.ToHexString(RandomNumberGenerator.GetBytes(16)), api ?? "http://localhost:5000/api/", udpHost, port ?? 5050);
                }
                else
                {
                    config = JsonSerializer.Deserialize<BotConfig>(await File.ReadAllTextAsync(path, stop.Token), JsonOptions)
                             ?? throw new InvalidDataException("Invalid bot config.");
                    config = config with { ApiUrl = api ?? config.ApiUrl, UdpHost = udpHost ?? config.UdpHost, UdpPort = port ?? config.UdpPort };
                }
                if (string.IsNullOrWhiteSpace(config.Name) || string.IsNullOrWhiteSpace(config.Secret) || config.UdpPort is < 1 or > 65535)
                    throw new ArgumentException("Config must contain a name, secret, and valid UDP port.");
                if (!Uri.TryCreate(config.ApiUrl, UriKind.Absolute, out var baseUri) ||
                    baseUri.Scheme is not ("http" or "https") ||
                    baseUri.UserInfo.Length != 0 || baseUri.Query.Length != 0 || baseUri.Fragment.Length != 0)
                    throw new ArgumentException("API URL must be an absolute HTTP or HTTPS base URL.");
                var baseUrl = baseUri.AbsoluteUri.TrimEnd('/');
                var host = config.UdpHost ?? baseUri.IdnHost;
                if (host.StartsWith('[') && host.EndsWith(']')) host = host[1..^1];
                if (Uri.CheckHostName(host) == UriHostNameType.Unknown || Encoding.UTF8.GetByteCount(host) >= 64)
                    throw new ArgumentException("UDP host must be a hostname or IP address of at most 63 bytes.");
                if (Encoding.UTF8.GetByteCount(baseUrl) >= 256 || Encoding.UTF8.GetByteCount(config.Name) >= 64)
                    throw new ArgumentException("The SDK supports API URLs up to 255 bytes and names up to 63 bytes.");

                using var client = Client.Open(new Config { BaseUrl = baseUrl, UdpHost = host, UdpPort = config.UdpPort });
                if (create)
                {
                    // Reserve the file before registering so an existing config cannot be overwritten.
                    var options = new FileStreamOptions { Mode = FileMode.CreateNew, Access = FileAccess.Write, Share = FileShare.None, Options = FileOptions.Asynchronous };
                    if (!OperatingSystem.IsWindows()) options.UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite;
                    await using (var file = new FileStream(path, options))
                    {
                        await JsonSerializer.SerializeAsync(file, config with { UdpHost = host }, JsonOptions, stop.Token);
                    }
                    stop.Token.ThrowIfCancellationRequested();
                    client.CreateChallenger(config.Name, config.Secret);
                    Console.WriteLine($"Registered {config.Name}; credentials saved to {path}.");
                    return 0;
                }
                if (!create && config.UdpHost is null)
                {
                    var login = client.Login(config.Name, config.Secret);
                    if (string.IsNullOrWhiteSpace(login.UdpHost)) throw new InvalidDataException("Login response did not include a UDP host.");
                    if (!string.Equals(host, login.UdpHost, StringComparison.OrdinalIgnoreCase))
                    {
                        client.Dispose();
                        using var advertisedHostClient = Client.Open(new Config { BaseUrl = baseUrl, UdpHost = login.UdpHost, UdpPort = config.UdpPort });
                        await RunBotAsync(advertisedHostClient, config, stop.Token);
                        return 0;
                    }
                }
                await RunBotAsync(client, config, stop.Token);
                return 0;
            }
            catch (OperationCanceledException) when (stop.IsCancellationRequested) { return 0; }
            catch (Exception ex) { Console.Error.WriteLine(ex.Message); return 1; }
            finally { Console.CancelKeyPress -= cancel; }
        }

        private static async Task RunBotAsync(Client client, BotConfig config, CancellationToken ct)
        {
            bool loggedIn = false;
            uint sequence = 0;
            string? matchId = null;
            int lastTurn = -1;
            var strategy = new BotStrategy(config.Strategy);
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
                        matchId = FindMatch(client, config.Name);
                        if (string.IsNullOrEmpty(matchId))
                        {
                            matchId = null;
                            await Task.Delay(1000, ct);
                            continue;
                        }
                        strategy = new BotStrategy(config.Strategy);
                        lastTurn = -1;
                        Console.WriteLine($"Playing match {matchId} using {config.Strategy}.");
                    }

                    ct.ThrowIfCancellationRequested();
                    var state = client.MatchState(matchId);
                    if (!BotStrategy.IsInProgress(state))
                    {
                        Console.WriteLine($"Match {matchId} finished.");
                        matchId = null;
                        continue;
                    }

                    if (state.TurnNumber > lastTurn)
                    {
                        if (strategy.Choose(state, config.Name) is { } command)
                        {
                            client.SendCommand(command, sequence++);
                            Console.WriteLine($"Turn {state.TurnNumber}, chose {command}.");
                        }
                        lastTurn = state.TurnNumber;
                    }
                    await Task.Delay(150, ct);
                }
                catch (SdkException ex) when (ex.HttpStatus == 408)
                {
                    continue;
                }
                catch (SdkException ex) when (loggedIn && (ex.HttpStatus is 401 or 404))
                {
                    if (matchId is not null && ex.HttpStatus == 404)
                        matchId = null;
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
}
