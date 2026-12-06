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

                using var client = BotConnection.FromConfig(config).OpenForRun(config);
                await new BotRunner().RunAsync(client, config, stop.Token);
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
}
