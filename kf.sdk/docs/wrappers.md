# The wrappers

A bot that is not written in C++ talks to the SDK through the **C ABI** — but a bot in
Python should not have to spell out `ctypes` by hand, and a bot in C# should not have to
write a `DllImport` for every function. The wrappers are that thin layer: they call the
same `kf_sdk_*` symbols and carry the answer into the language's own types.

| Language | The wrapper | Built on | Tests |
|---|---|---|---|
| Python | `kf.sdk/wrappers/python` | `ctypes` | `pytest tests` |
| C# | `kf.sdk/wrappers/dotnet` | P/Invoke | `dotnet test` |
| Rust | `kf.sdk/wrappers/rust` | hand-written FFI + `libloading` | `cargo test` |
| Go | `kf.sdk/wrappers/go` | cgo | `go test ./...` |

**No wrapper re-implements the protocol.** A wrapper knows nothing about what a
`hit_main` means on the wire: it hands the command to the ABI and gets the answer back.

## The API all four wrappers expose

For 4FFA, use `JoinFreeForAll` (.NET, Go) or `join_free_for_all` (Python, Rust) after login. Read the full roster with `MatchRoster` (.NET), `MatchRosterJSON` (Go), or `match_roster_json` (Python, Rust). The wrappers release native buffers automatically; use a native SDK build that includes the new exports.

The same operation is called the same thing in every language, so a bot can move from one
to the other without learning a second vocabulary.

| Operation | Python | C# | Rust | Go |
|---|---|---|---|---|
| the ABI revision | `abi_version()` | `Client.AbiVersion()` | `abi_version()` | `AbiVersion()` |
| open a client | `Client.open(config)` | `Client.Open(config)` | `Client::open(config)` | `Open(config)` |
| close a client | `close()` / `with` | `Dispose()` / `using` | `Drop` | `Close()` |
| register a challenger | `create_challenger(name, secret)` | `CreateChallenger(name, secret)` | `create_challenger(name, secret)` | `CreateChallenger(name, secret)` |
| log in | `login(name, secret)` | `Login(name, secret)` | `login(name, secret)` | `Login(name, secret)` |
| join the lobby | `lobby_join()` | `LobbyJoin()` | `lobby_join()` | `LobbyJoin()` |
| read the lobby | `lobby_status()` | `LobbyStatus()` | `lobby_status()` | `LobbyStatus()` |
| read a match | `match_state(match_id)` | `MatchState(matchId)` | `match_state(match_id)` | `MatchState(matchID)` |
| open a stream | `open_stream(match_id)` | `OpenStream(matchId)` | `open_stream(match_id)` | `OpenStream(matchID)` |
| send a command | `send_command(command, seq)` | `SendCommand(command, seq)` | `send_command(command, seq)` | `SendCommand(command, seq)` |
| poll a frame | `stream.next(timeout_ms)` | `stream.Next(timeoutMs)` | `stream.next(timeout_ms)` | `stream.Next(timeoutMs)` |
| stream by callback | `stream.open_callback(fn)` | `stream.OpenCallback(fn)` | `stream.open_callback(fn)` | `stream.OpenCallback(fn)` |
| a state as JSON | `match_state_to_json(state)` | `Client.MatchStateToJson(state)` | `match_state_to_json(&state)` | `MatchStateToJSON(state)` |
| a frame as JSON | `frame_to_json(frame)` | `Client.FrameToJson(frame)` | `frame_to_json(&frame)` | `FrameToJSON(frame)` |

The commands are the ABI's: `MOVE`, `TURN_LEFT`, `TURN_RIGHT`, `HIT_MAIN`, `HIT_OFF` — in
Python `Command.MOVE`, in C# `Command.Move`, in Rust `Command::Move`, in Go `CommandMove`.

The errors are the ABI's too: Python raises `SdkError`, C# throws `SdkException`, Rust
returns `Err(SdkError)` and Go returns `*SdkError` (which implements `error`). Every one
carries the status code, the HTTP status and the message. The message is the ABI's own, so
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

## Rust

The crate is `kf-sdk`; its suite is `tests/wrapper.rs`. The FFI is hand-written
(`src/ffi.rs`) rather than generated by bindgen — bindgen was not available in
the build environment — and the layout test pins the result to the numbers the C
compiler reports, so a change in the header fails the suite rather than
corrupting memory.

```shell
cd kf.sdk/wrappers/rust
cargo test --offline      # or `cargo test` with network
```

```rust
use kf_sdk::{Client, Command, Config};

let client = Client::open(Config::default())?;
let _session = client.login("my-bot", "my-secret")?;

let joined = client.lobby_join()?;
let state = client.match_state(&joined.match_id)?;
println!("{} {} vs {}", state.turn_number, state.fighter1.name, state.fighter2.name);

client.send_command(Command::Move, 1)?;
```

The models are structs; the vocabulary is an enum, and an unknown value stays
`Unknown(n)` instead of breaking the bot:

```rust
assert_eq!(state.fighter1.direction, Direction::North);
assert_eq!(state.fighter1.main_weapon, MainWeapon::Sword);
```

### The stream

```rust
let mut stream = client.open_stream(&joined.match_id)?;
while running {
    match stream.next(1000)? {
        Some(frame) => println!("{} {:?}", frame.turn_number, frame.events),
        None => continue,                 // the wait expired
    }
}
```

`next` returns `Ok(None)` when the wait expired and `Err(SdkError)` when the
stream failed. The callback style is available too; it runs on the SDK's own
thread:

```rust
stream.open_callback(|frame| println!("{}", frame.turn_number));
```

`Client` destroys its handle on `Drop`; `Stream` closes and destroys on `Drop`.
The crate loads the library at runtime: `KF_SDK_LIBRARY` first, then the
platform name, then the SDK's build directory.

## Go

The module is `kf.sdk/wrappers/go`, package `kfsdk`. cgo includes the C header
and links the shared library; the Go structs are converted from the C structs,
so the layout is cgo's and cannot drift.

```shell
cd kf.sdk/wrappers/go
go test ./...

# another build:
CGO_LDFLAGS="-L/path/to/kf.sdk/build -lkf_sdk_c" go test ./...
```

```go
client, err := kfsdk.Open(kfsdk.DefaultConfig())
if err != nil {
    log.Fatal(err)
}
defer client.Close()

if _, err := client.Login("my-bot", "my-secret"); err != nil {
    log.Fatal(err)
}
joined, err := client.LobbyJoin()
state, err := client.MatchState(joined.MatchID)
fmt.Println(state.TurnNumber, state.Fighter1.Name, state.Fighter2.Name)

client.SendCommand(kfsdk.CommandMove, 1)
```

A failure returns `*SdkError`, which implements `error`; `errors.As` finds it.

### The stream

```go
stream, err := client.OpenStream(matchID)
if err != nil {
    log.Fatal(err)
}
defer stream.Destroy()

for running {
    frame, err := stream.Next(1000)
    if err != nil {
        log.Fatal(err)
    }
    if frame == nil {
        continue          // the wait expired
    }
    fmt.Println(frame.TurnNumber, len(frame.Events))
}
```

The callback style is available too; it runs on the SDK's own thread:

```go
stream.OpenCallback(func(frame *kfsdk.Frame) {
    fmt.Println(frame.TurnNumber)
})
stream.OpenCallbackWithError(onFrame, func(err *kfsdk.SdkError) { ... })
```

`Close` stops the delivery; `Destroy` closes and releases the stream. cgo links
the library at build time, and the `#cgo` rpath points the test binary at the
SDK's build directory; no runtime variable is needed on macOS or Linux.
Windows needs an import library and is not exercised.


## How a wrapper finds the library

Python, C# and Rust load the shared library at runtime, and look in the same places:

1. `KF_SDK_LIBRARY` — the full path of the library. It wins everywhere, so a developer
   can point a wrapper at a freshly built library without touching the code.
2. The platform's own name — `libkf_sdk_c.dylib`, `libkf_sdk_c.so`, `kf_sdk_c.dll`.
3. The SDK's build directory — `kf.sdk/build`, found by walking up from the package (the
   Python one), from the assembly (the C# one) or from the crate (the Rust one).

```shell
KF_SDK_LIBRARY=/path/to/kf.sdk/build/libkf_sdk_c.dylib python3 -m pytest tests
```

Go links the library at build time instead: its `#cgo LDFLAGS` point at
`kf.sdk/build`, the rpath puts the test binary next to the dylib, and
`CGO_LDFLAGS="-L/path/to/kf.sdk/build -lkf_sdk_c"` points a build at another
copy.

## The test surface all four wrappers have

No suite needs a server — they only talk to a port nothing listens on:

1. **`abi_version()` is at least 1.**
2. **A client opens and closes.** A config pointing at a closed port still opens — the
   client is lazy about the network.
3. **A transport failure is a transport failure.** A call against `http://127.0.0.1:1`
   reports the transport status, not a generic one.
4. **The struct layout matches the ABI.** Rust asserts the sizes and the offsets against
   the numbers the C compiler reports; Go gets the layout from cgo and asserts the same
   numbers. A layout change in the C header fails the test instead of corrupting memory.
5. **The JSON escape hatch round-trips.** A state built in the wrapper goes out as JSON
   and the fields come back as they went in.
6. **The command enum matches.** `MOVE` is 0, `HIT_OFF` is 4, and the names line up.
7. **The error mapping is complete.** Every ABI status has a name in the wrapper's enum.

## What the wrappers do not do

- **They are not bot frameworks.** There is no event loop and no strategy in any
  language; the wrapper carries the protocol and the bot decides what to do with it.
- **They never print.** No wrapper writes to stdout — the caller prints, and the
  caller chooses the format.
- **They add nothing to the error.** The message of an exception is the ABI's message.
- **They do not own the session.** The ABI's client holds the name, the token and the
  seed; the wrapper only carries them.

## The gaps

- **The shared example bots are not written.** The plan's Task 5 asks for one bot in each
  language; the wrapper suites already exercise the same surface.
- **The Rust FFI is hand-written.** bindgen was not available when the crate landed, so
  `src/ffi.rs` spells the structs out and the layout test pins them. bindgen would remove
  that duplication.
- **The wrappers carry the ABI's limits.** A string longer than its buffer is truncated,
  and the ABI cannot report it — see [c-abi.md](c-abi.md).
