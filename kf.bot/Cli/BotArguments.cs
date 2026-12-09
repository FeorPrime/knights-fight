namespace KnightFight.Bot;

internal sealed record BotArguments(
    string ConfigPath, string? ChallengerName, string? ApiUrl, string? UdpHost, int? UdpPort, bool Adopt, bool FreeForAll = false)
{
    public const string Usage =
        "Usage: kf.bot create <config.json> <name> [--api URL] [--udp-host HOST] [--udp-port PORT] | run <config.json> [--api URL] [--udp-host HOST] [--udp-port PORT] [--adopt] [--queue ranked|4ffa]";

    public static BotArguments? Parse(string[] args)
    {
        if (args.Length < 2 || args[0] is not ("create" or "run"))
            return null;

        var create = args[0] == "create";
        if (create && (args.Length < 3 || args[2].StartsWith("--")))
            throw new ArgumentException("A challenger name is required.");

        string? apiUrl = null;
        string? udpHost = null;
        int? udpPort = null;
        var adopt = false;
        var freeForAll = false;
        for (var i = create ? 3 : 2; i < args.Length;)
        {
            var option = args[i];
            if (!create && option == "--adopt")
            {
                adopt = true;
                i++;
                continue;
            }

            if (i + 1 >= args.Length)
                throw new ArgumentException($"Missing value for {option}.");

            var value = args[i + 1];
            switch (option)
            {
                case "--api": apiUrl = value; break;
                case "--udp-host": udpHost = value; break;
                case "--udp-port": udpPort = int.Parse(value); break;
                case "--queue" when !create && value is "ranked" or "4ffa": freeForAll = value == "4ffa"; break;
                default: throw new ArgumentException($"Unknown option {option}.");
            }
            i += 2;
        }

        return new BotArguments(args[1], create ? args[2] : null, apiUrl, udpHost, udpPort, adopt, freeForAll);
    }
}
