# KnightFight bot

The bot registers a challenger, saves its credentials, and repeatedly joins and plays matches using the C# SDK wrapper. It requires .NET 10 and the native SDK shared library.

```bash
cmake -S kf.sdk -B kf.sdk/build
cmake --build kf.sdk/build --target kf_sdk_c -j
dotnet test kf.bot.Tests
```

The wrapper finds the library in the repository build directory. For a standalone publish, put the library beside the executable or set `KF_SDK_LIBRARY` to the full path of the library. Its filename is `libkf_sdk_c.dylib` on macOS, `libkf_sdk_c.so` on Linux, and `kf_sdk_c.dll` on Windows.

```bash
dotnet run --project kf.bot -- create bots/bot.json BotName \
  --api https://arena.example.com/api --udp-host game.example.com --udp-port 5050
dotnet run --project kf.bot -- run bots/bot.json
```

Both commands accept `--api`, `--udp-host`, and `--udp-port`. Creation saves the UDP host independently of `apiUrl`. If `udpHost` is absent or null, the bot uses the API hostname. Existing non-null `udpHost` values now control where commands go. For a local development API, use `--udp-port 5051`. Overrides on `run` apply for that invocation.

Set the config's `strategy` field to one of these values.

| Value | Behavior |
|---|---|
| `duel` | Default. Find a position where the equipped weapon can hit and prefer positions inside the next shrinking ring. |
| `center` | Close on the middle, then look for attacks. Raise the shield against a frontal threat in the center when out of attack range. |
| `bonusThenCenter` | Seek a reachable Ring or a Heart when below full health, then move to the center. |
| `bonusThenDuel` | Pick up one bonus of any type, choosing the one reachable in the fewest actions. Then close on the opponent and attack, with the same shield tactic near the center. |
| `flank` | Seek attack positions beside or behind the opponent, favoring routes outside their current attack range. |

The tactical strategies use the hammer to push a target out of bounds or disrupt an immediate spear attack when the target is one square ahead. They prefer paths outside the opponent's current weapon range and account for Horse and Reverse movement.

The config contains a plaintext secret. Keep it under the ignored `bots/` directory. On Unix the bot creates the file with owner-only permissions. It writes credentials before registration so they survive an interrupted response. Press Ctrl+C to stop. An in-flight synchronous SDK call can delay shutdown, including the lobby long poll.
