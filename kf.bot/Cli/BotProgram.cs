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

                using var client = arguments.Adopt
                    ? await OpenOrAdoptAsync(config, stop.Token)
                    : BotConnection.FromConfig(config).OpenForRun(config);
                using var weights = config.Strategy == Strategy.DecisionTree
                    ? new TreeWeightStore(config.ResolveWeightsPath(arguments.ConfigPath))
                    : null;
                await new BotRunner().RunAsync(client, config, weights, stop.Token);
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

    private static async Task<Kf.Sdk.Client> OpenOrAdoptAsync(BotConfig config, CancellationToken cancellationToken)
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
