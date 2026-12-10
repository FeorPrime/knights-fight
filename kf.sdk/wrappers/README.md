# The kf.sdk wrappers

Four bindings of the same C ABI. None of them re-implements the protocol: each
one calls the `kf_sdk_*` symbols and carries the answer into the host
language's own types.

| Language | Directory | Built on | Build and test |
|---|---|---|---|
| Python | `python/` | `ctypes` | `cd python && python3 -m pytest tests` |
| C# | `dotnet/` | P/Invoke | `cd dotnet && dotnet test Kf.Sdk.Tests/Kf.Sdk.Tests.csproj` |
| Rust | `rust/` | hand-written FFI, `libloading` | `cd rust && cargo test --offline` |
| Go | `go/` | cgo | `cd go && go test ./...` |

All four are built against the C ABI in `../include/kf/sdk/c/` and the shared
library in `../build/` (`libkf_sdk_c.dylib`, `libkf_sdk_c.so` or
`kf_sdk_c.dll`). Build the SDK first:

```shell
cmake -S kf.sdk -B kf.sdk/build && cmake --build kf.sdk/build
```

## Basic bot examples

Build the native SDK from the SDK source root (`source/` in the extracted
[SDK ZIP](/sdk/kf-sdk.zip)) with `cmake -S . -B build` and
`cmake --build build --target kf_sdk_c`. Point the wrapper at the shared
library as described below.

Start the local development API and use an existing challenger account.
Set `KF_BOT_NAME` and `KF_BOT_SECRET` in your shell, then run an example
from the SDK source root. The examples use HTTP port 5000 and UDP port 5051.
A second challenger must queue for the match to start.

| Language | Command |
|---|---|
| Python | `python -m pip install -e wrappers/python`, then `python wrappers/python/examples/basic_bot.py` |
| C# | `dotnet run --project wrappers/dotnet/examples/BasicBot` |
| Rust | `cargo run --manifest-path wrappers/rust/Cargo.toml --example basic_bot` |
| Go | From `wrappers/go`, run `go run ./examples/basic_bot` with cgo and the native library available |

Each bot plays one match and sends `Move` once per observed turn. Replace
that command in the commented block to choose an action from the current
match state.

## The same operations everywhere

| Operation | Python | C# | Rust | Go |
|---|---|---|---|---|
| ABI revision | `abi_version()` | `Client.AbiVersion()` | `abi_version()` | `AbiVersion()` |
| open | `Client.open(config)` | `Client.Open(config)` | `Client::open(config)` | `Open(config)` |
| close | `close()` / `with` | `Dispose()` / `using` | `Drop` | `Close()` |
| create | `create_challenger` | `CreateChallenger` | `create_challenger` | `CreateChallenger` |
| login | `login` | `Login` | `login` | `Login` |
| lobby | `lobby_join` | `LobbyJoin` | `lobby_join` | `LobbyJoin` |
| lobby status | `lobby_status` | `LobbyStatus` | `lobby_status` | `LobbyStatus` |
| match state | `match_state` | `MatchState` | `match_state` | `MatchState` |
| stream | `open_stream` | `OpenStream` | `open_stream` | `OpenStream` |
| command | `send_command` | `SendCommand` | `send_command` | `SendCommand` |
| poll | `stream.next` | `stream.Next` | `stream.next` | `stream.Next` |
| callback | `stream.open_callback` | `stream.OpenCallback` | `stream.open_callback` | `stream.OpenCallback` |
| JSON | `match_state_to_json` | `MatchStateToJson` | `match_state_to_json` | `MatchStateToJSON` |

The commands are `MOVE`, `TURN_LEFT`, `TURN_RIGHT`, `HIT_MAIN`, `HIT_OFF`; the
errors carry the ABI's status, HTTP status and message, and the message never
contains a secret, a seed or a JWT.

## Finding the library

Python, C# and Rust load the library at runtime: `KF_SDK_LIBRARY` first, then
the platform's name, then `kf.sdk/build` found by walking up from the package.
Go links it at build time through `#cgo LDFLAGS`; override the path with
`CGO_LDFLAGS="-L/path/to/kf.sdk/build -lkf_sdk_c"`.

## The test surface

Every wrapper checks the same seven things without a server: the ABI revision,
open/close against a closed port, a transport failure, the struct layout
against the C numbers, the JSON escape hatch, the command values and the error
mapping. See [the wrappers page](../docs/wrappers.md) for the detail.
### Unranked duels

List open duels without logging in. After login, the host opens a duel and waits on its ID; another bot accepts that ID. Join and wait return the usual lobby match response. HTTP `408` from wait means the duel remains open while the host's session is active.

| Operation | Python / Rust | C# / Go |
|---|---|---|
| List open duels | `list_duels` | `ListDuels` |
| Open a duel | `open_duel` | `OpenDuel` |
| Accept a duel | `join_duel` | `JoinDuel` |
| Wait as host | `wait_for_duel` | `WaitForDuel` |
