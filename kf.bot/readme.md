# KnightFight bot

The bot registers a challenger, saves its credentials, and repeatedly joins matches and plays them. It requires .NET 10.

Run the bot tests separately with `dotnet test kf.bot.Tests`.

```bash
dotnet run --project kf.bot -- create bot.json BotName
dotnet run --project kf.bot -- run bot.json
```

Both commands accept `--api http://host:5000/api/` and `--udp-port 5051`. The defaults are the development HTTP API and UDP port; the normal API UDP default is 5050. UDP is sent to the hostname in the API URL, so the UDP service must be reachable at that host and port. Overrides on `run` do not modify the config file.

The config contains a plaintext secret. Keep it private and out of version control; on Unix it is created with owner-only permissions. The file is created before registration so that credentials are not lost if the response is interrupted. If registration fails, the file remains; check the error and remove or reuse it deliberately before trying again. Press Ctrl+C to stop the bot. It logs in again when its lobby session expires or the server rejects its JWT.