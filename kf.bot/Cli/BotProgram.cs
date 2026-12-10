namespace KnightFight.Bot;

public static class BotProgram
{
    public static async Task<int> RunAsync(string[] args)
    {
        using var stop = new CancellationTokenSource();
        ConsoleCancelEventHandler cancel = (_, e) =>
        {
            e.Cancel = true;
            stop.Cancel();
        };
        Console.CancelKeyPress += cancel;

        try
        {
            if (args.FirstOrDefault() == "duel")
                return await RunDuelAsync(args, stop.Token);
            if (args.FirstOrDefault() == "dragon")
            {
                if (args is not (["dragon", _] or ["dragon", _, "--train-only" or "--adopt"]))
                    throw new ArgumentException("Usage: kf.bot dragon <config.json> [--train-only|--adopt]");
                var config = await new BotConfigFile().LoadAsync(args[1], stop.Token);
                await new DragonDuelRunner(TimeProvider.System).RunAsync(config, args[1],
                    trainOnly: args.ElementAtOrDefault(2) == "--train-only",
                    adopt: args.ElementAtOrDefault(2) == "--adopt", ct: stop.Token);
                return 0;
            }

            var arguments = BotArguments.Parse(args);
            if (arguments is null)
            {
                Console.Error.WriteLine(BotArguments.Usage);
                return 1;
            }

            var configFile = new BotConfigFile();
            if (arguments.ChallengerName is { } name)
            {
                await new BotRegistration(configFile).RegisterAsync(arguments.ConfigPath, name,
                    arguments.ApiUrl, arguments.UdpHost, arguments.UdpPort, stop.Token);
            }
            else
            {
                var config = await configFile.LoadAsync(arguments.ConfigPath, stop.Token);
                config = config with
                {
                    ApiUrl = arguments.ApiUrl ?? config.ApiUrl,
                    UdpHost = arguments.UdpHost ?? config.UdpHost,
                    UdpPort = arguments.UdpPort ?? config.UdpPort
                };

                if (config.Strategy == Strategy.Dragon)
                {
                    if (arguments.FreeForAll)
                        throw new ArgumentException("Dragon only plays duels.");
                    await new DragonDuelRunner(TimeProvider.System).RunAsync(config, arguments.ConfigPath,
                        trainOnly: false, adopt: arguments.Adopt, ct: stop.Token);
                    return 0;
                }

                using var client = arguments.Adopt
                    ? await OpenOrAdoptAsync(config, stop.Token)
                    : BotConnection.FromConfig(config).OpenForRun(config);
                using var weights = config.Strategy == Strategy.DecisionTree
                    ? new TreeWeightStore(config.ResolveWeightsPath(arguments.ConfigPath))
                    : null;
                await new BotRunner().RunAsync(client, config, weights, stop.Token,
                    freeForAll: arguments.FreeForAll || config.Strategy == Strategy.FreeForAll);
            }

            return 0;
        }
        catch (OperationCanceledException) when (stop.IsCancellationRequested)
        {
            return 0;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine(ex.Message);
            return 1;
        }
        finally
        {
            Console.CancelKeyPress -= cancel;
        }
    }

    private static async Task<int> RunDuelAsync(string[] args, CancellationToken ct)
    {
        if (args is ["duel", "list"] or ["duel", "list", "--api", _])
        {
            using var reader = Kf.Sdk.Client.Open(new Kf.Sdk.Config
            {
                BaseUrl = args.Length == 4 ? args[3] : "http://localhost:5000/api"
            });
            foreach (var duel in reader.ListDuels())
                Console.WriteLine($"{duel.Id}\t{duel.Challenger}\t{duel.OpenedAt}");
            return 0;
        }

        if (args is not (["duel", "open", _] or ["duel", "join" or "wait", _, _]))
            throw new ArgumentException("Usage: kf.bot duel list [--api URL] | duel open <config.json> | duel join <config.json> <id> | duel wait <config.json> <id>");

        var config = await new BotConfigFile().LoadAsync(args[2], ct);
        if (config.Strategy is Strategy.Dragon or Strategy.FreeForAll)
            throw new ArgumentException("Use run with Dragon or 4FFA strategy configs.");
        using var client = BotConnection.FromConfig(config).OpenForRun(config);
        client.Login(config.Name, config.Secret);
        var id = args.Length == 4 ? args[3] : client.OpenDuel().Id;
        if (args[1] == "open") Console.WriteLine($"Opened duel {id}.");

        Kf.Sdk.LobbyJoin joined;
        while (true)
        {
            ct.ThrowIfCancellationRequested();
            try
            {
                joined = args[1] == "join" ? client.JoinDuel(id) : client.WaitForDuel(id);
                break;
            }
            catch (Kf.Sdk.SdkException ex) when (ex.HttpStatus == 408 && args[1] != "join")
            {
                Console.WriteLine($"No opponent yet. Duel {id} is still open.");
            }
            catch (Kf.Sdk.SdkException ex) when (ex.HttpStatus == 401 && args[1] != "join")
            {
                client.Login(config.Name, config.Secret);
            }
        }

        Console.WriteLine($"Playing unranked match {joined.MatchId} against {joined.Opponent}.");
        using var weights = config.Strategy == Strategy.DecisionTree
            ? new TreeWeightStore(config.ResolveWeightsPath(args[2])) : null;
        await new BotRunner().RunAsync(client, config, weights, ct, joined.MatchId);
        return 0;
    }

    internal static async Task<Kf.Sdk.Client> OpenOrAdoptAsync(BotConfig config, CancellationToken cancellationToken)
    {
        var connection = BotConnection.FromConfig(config);
        var client = connection.Open();
        try
        {
            client.Login(config.Name, config.Secret);
        }
        catch (Kf.Sdk.SdkException ex) when (ex.HttpStatus == 403)
        {
            client.Dispose();
            cancellationToken.ThrowIfCancellationRequested();

            using var registrationClient = connection.Open();
            registrationClient.CreateChallenger(config.Name, config.Secret);
            client = connection.Open();
            try
            {
                client.Login(config.Name, config.Secret);
            }
            catch
            {
                client.Dispose();
                throw;
            }
        }
        catch
        {
            client.Dispose();
            throw;
        }

        client.Dispose();
        return connection.OpenForRun(config);
    }
}
