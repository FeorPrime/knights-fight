using Kf.Sdk;

var name = Environment.GetEnvironmentVariable("KF_BOT_NAME")
    ?? throw new InvalidOperationException("Set KF_BOT_NAME.");
var secret = Environment.GetEnvironmentVariable("KF_BOT_SECRET")
    ?? throw new InvalidOperationException("Set KF_BOT_SECRET.");

using var client = Client.Open(new Config { UdpPort = 5051 });
client.Login(name, secret);

string matchId;
while (true)
{
    try
    {
        matchId = client.LobbyJoin().MatchId;
        break;
    }
    catch (SdkException error) when (error.HttpStatus == 408)
    {
        // The lobby wait expired. The bot is still queued.
    }
}

using var stream = client.OpenStream(matchId);
var lastTurn = -1;
uint sequence = 1;
while (true)
{
    var state = client.MatchState(matchId);
    if (state.Status != "InProgress")
    {
        break;
    }

    if (state.TurnNumber > lastTurn)
    {
        // Replace Move with your strategy. Use name to find your fighter
        // in state.Fighter1 or state.Fighter2, then inspect the board.
        client.SendCommand(Command.Move, sequence++);
        lastTurn = state.TurnNumber;
    }

    // A frame wakes the loop. On timeout, check the state again.
    stream.Next(1000);
}
