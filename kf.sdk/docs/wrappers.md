# The wrappers

A bot that is not written in C++ talks to the SDK through the **C ABI** — but a bot in
Python should not have to spell out `ctypes` by hand, and a bot in C# should not have to
write a `DllImport` for every function. The wrappers are that thin layer: they call the
same `kf_sdk_*` symbols and carry the answer into the language's own types.

| Language | The wrapper | Built on |
|---|---|---|
| Python | `kf.sdk/wrappers/python` | `ctypes` |
| C# | `kf.sdk/wrappers/dotnet` | P/Invoke |
| Rust | — | planned |
| Go | — | planned |

**No wrapper re-implements the protocol.** A wrapper knows nothing about what a
`hit_main` means on the wire: it hands the command to the ABI and gets the answer back.

## The API both wrappers expose

The same operation is called the same thing in both languages, so a bot can move from one
to the other without learning a second vocabulary.

| Operation | Python | C# |
|---|---|---|
| the ABI revision | `abi_version()` | `Client.AbiVersion()` |
| open a client | `Client.open(config)` | `Client.Open(config)` |
| close a client | `close()` / `with` | `Dispose()` / `using` |
| register a challenger | `create_challenger(name, secret)` | `CreateChallenger(name, secret)` |
| log in | `login(name, secret)` | `Login(name, secret)` |
| join the lobby | `lobby_join()` | `LobbyJoin()` |
| read the lobby | `lobby_status()` | `LobbyStatus()` |
| read a match | `match_state(match_id)` | `MatchState(matchId)` |
| open a stream | `open_stream(match_id)` | `OpenStream(matchId)` |
| send a command | `send_command(command, seq)` | `SendCommand(command, seq)` |
| poll a frame | `stream.next(timeout_ms)` | `stream.Next(timeoutMs)` |
| stream by callback | `stream.open_callback(fn)` | `stream.OpenCallback(fn)` |
| a state as JSON | `match_state_to_json(state)` | `Client.MatchStateToJson(state)` |
| a frame as JSON | `frame_to_json(frame)` | `Client.FrameToJson(frame)` |

The commands are the ABI's: `MOVE`, `TURN_LEFT`, `TURN_RIGHT`, `HIT_MAIN`, `HIT_OFF` — in
Python `Command.MOVE`, in C# `Command.Move`.

The errors are the ABI's too: Python raises `SdkError`, C# throws `SdkException`, and both
carry the status code, the HTTP status and the message. The message is the ABI's own, so
it never carries a secret, a seed or a JWT.

## Python

```shell
pip install -e kf.sdk/wrappers/python
```

The package needs nothing but the standard library — `ctypes` is in it. `pytest` is the
only extra, and only for the tests.

```python
from kf_sdk import Client, Command, Config

with Client.open(Config(base_url='http://localhost:5000/api')) as client:
    client.login('my-bot', 'my-secret')

    joined = client.lobby_join()
    state = client.match_state(joined.match_id)
    print(state.turn_number, state.fighter1.name, state.fighter2.name)

    client.send_command(Command.MOVE, seq=1)
```

The models are dataclasses, so a bot can read them field by field
(`state.fighter1.hit_points`) or carry them around as they are. The `char[N]` fields of
the ABI arrive as `str` and the flags as `bool`:

```python
from kf_sdk import Direction, MainWeapon

print(state.fighter1.direction is Direction.NORTH)     # True
print(state.fighter1.main_weapon is MainWeapon.SWORD)  # True
```

A value the SDK does not know stays the plain number, so an unknown weapon cannot break a
bot.

### The stream

```python
stream = client.open_stream(match_id)

while running:
    frame = stream.next(1000)
    if frame is None:
        continue          # the wait expired without a frame
    print(frame.turn_number, len(frame.events))
```

`next` returns `None` when the wait expired and raises `SdkError` when the stream failed.
The callback style is available too:

```python
def on_frame(frame):
    print(frame.turn_number)

stream.open_callback(on_frame)
```

The callback runs on the SDK's own thread, so it must not block.

### The tests

```shell
cd kf.sdk/wrappers/python
python3 -m pytest tests
```

## C#

The wrapper is a class library for **net10.0**:

```shell
dotnet build kf.sdk/wrappers/dotnet/Kf.Sdk/Kf.Sdk.csproj
```

A bot references it the way it references any other project:

```xml
<ProjectReference Include="..\..\kf.sdk\wrappers\dotnet\Kf.Sdk\Kf.Sdk.csproj" />
```

```csharp
using Kf.Sdk;

using var client = Client.Open(new Config { BaseUrl = "http://localhost:5000/api" });
client.Login("my-bot", "my-secret");

var joined = client.LobbyJoin();
var state = client.MatchState(joined.MatchId);
Console.WriteLine($"{state.TurnNumber} {state.Fighter1.Name} vs {state.Fighter2.Name}");

client.SendCommand(Command.Move, seq: 1);
```

The models are classes with init-only properties, and the vocabulary is an enum:

```csharp
Console.WriteLine(state.Fighter1.Direction == Direction.North);
Console.WriteLine(state.Fighter1.MainWeapon == MainWeapon.Sword);
```

### The stream

```csharp
using var stream = client.OpenStream(matchId);

while (running)
{
    var frame = stream.Next(1000);
    if (frame is null)
    {
        continue;      // the wait expired without a frame
    }
    Console.WriteLine($"{frame.TurnNumber} {frame.Events.Count}");
}
```

`Next` returns `null` when the wait expired and throws `SdkException` when the stream
failed. The callback style is available too:

```csharp
stream.OpenCallback(frame => Console.WriteLine(frame.TurnNumber));
```

### The tests

```shell
cd kf.sdk/wrappers/dotnet
dotnet test Kf.Sdk.Tests/Kf.Sdk.Tests.csproj
```

## How a wrapper finds the library

Both wrappers load the shared library at runtime, and both look in the same places:

1. `KF_SDK_LIBRARY` — the full path of the library. It wins everywhere, so a developer
   can point a wrapper at a freshly built library without touching the code.
2. The platform's own name — `libkf_sdk_c.dylib`, `libkf_sdk_c.so`, `kf_sdk_c.dll`.
3. The SDK's build directory — `kf.sdk/build`, found by walking up from the package (the
   Python one) or from the assembly (the C# one).

```shell
KF_SDK_LIBRARY=/path/to/kf.sdk/build/libkf_sdk_c.dylib python3 -m pytest tests
```

## The test surface both wrappers have

Neither suite needs a server — they only talk to a port nothing listens on:

1. **`abi_version()` is at least 1.**
2. **A client opens and closes.** A config pointing at a closed port still opens — the
   client is lazy about the network.
3. **A transport failure is a transport failure.** A call against `http://127.0.0.1:1`
   reports the transport status, not a generic one.
4. **The struct layout matches the ABI.** The wrapper asserts the size and the offsets of
   a few fields of `kf_sdk_match_state` and `kf_sdk_frame`, so a layout change in the C
   header fails the test instead of corrupting memory.
5. **The JSON escape hatch round-trips.** A state built in the wrapper goes out as JSON
   and the fields come back as they went in.
6. **The command enum matches.** `MOVE` is 0, `HIT_OFF` is 4, and the names line up.
7. **The error mapping is complete.** Every ABI status has a name in the wrapper's enum.

## What the wrappers do not do

- **They are not bot frameworks.** There is no event loop and no strategy in either
  language; the wrapper carries the protocol and the bot decides what to do with it.
- **They never print.** Neither wrapper writes to stdout — the caller prints, and the
  caller chooses the format.
- **They add nothing to the error.** The message of an exception is the ABI's message.
- **They do not own the session.** The ABI's client holds the name, the token and the
  seed; the wrapper only carries them.

## The gaps

- **Rust and Go are not written.** The plan for them is
  `docs/superpowers/plans/2026-11-28-kf-sdk-language-wrappers.md`; the two wrappers that
  exist prove the surface is enough.
- **The wrappers carry the ABI's limits.** A string longer than its buffer is truncated,
  and the ABI cannot report it — see [c-abi.md](c-abi.md).
