# The kf.sdk language wrappers — Python, C#, Rust and Go

> **Status (2026-12-01): executed except the shared examples.** Tasks 1–4 are done — Python (`ctypes`), C# (P/Invoke), Rust (hand-written FFI + `libloading`) and Go (cgo) all bind the same C ABI with their own passing suites. `kf.sdk/docs/wrappers.md` and `kf.sdk/wrappers/README.md` document all four. The remaining part of Task 5 is the shared example bots. The C ABI these plans reconcile against is `kf.sdk/include/kf/sdk/c/kf_sdk.h` and `kf_sdk_types.h`, revision 1.

**Goal:** a bot written in any of the four languages talks to the KnightFight API through the
`kf.sdk` C ABI, so the protocol has exactly one implementation.

**Status of the inputs.** This plan is written against the C ABI that
`docs/superpowers/plans/2026-11-27-kf-sdk-library.md` Task 12 specifies. The wrappers are built
AFTER that task lands, and the first step of each wrapper task reconciles this plan with the
header that actually exists (`kf.sdk/include/kf/sdk/c/kf_sdk_types.h` and
`kf.sdk/include/kf/sdk/c/kf_sdk.h`). Where the two disagree, the header wins and this plan is
amended.

## The ground rules

- **One ABI, four bindings.** No wrapper re-implements the protocol. Every one of them calls the
  same `kf_sdk_*` symbols; none of them knows what a "hit_main" means on the wire.
- **The same names everywhere.** The same operation is called the same thing in all four
  languages, so a bot can move from one to another without learning a second vocabulary.
- **The wrappers own no state of their own.** A wrapper is a marshalling layer: it converts
  between the ABI's fixed-layout structs and the language's own types.
- **No secret ever crosses into a log, an exception message or a repr.** The ABI's
  `kf_sdk_error.message` is already safe to log; the wrappers must not add to it.
- **A wrapper never throws on a C++-side failure.** Every call that can fail raises/returns the
  language's idiomatic error, carrying the ABI's status code, HTTP status and message.
- **The wrappers are thin.** No business logic, no retries, no reordering. The SDK owns the
  behaviour; a wrapper only carries it.

## The API every wrapper exposes

The same surface in all four languages. The C column is the ABI symbol.

| Operation | C | Python | C# | Rust | Go |
|---|---|---|---|---|---|
| the ABI revision | `kf_sdk_abi_version` | `abi_version()` | `AbiVersion` | `abi_version()` | `AbiVersion()` |
| open a client | `kf_sdk_client_create` | `Client.open(config)` | `Client.Open(config)` | `Client::open(config)` | `Open(config)` |
| close a client | `kf_sdk_client_destroy` | `close()` / context manager | `Dispose()` / `using` | `Drop` | `Close()` |
| register a challenger | `kf_sdk_client_create_challenger` | `create_challenger(name, secret)` | `CreateChallenger(name, secret)` | `create_challenger(name, secret)` | `CreateChallenger(name, secret)` |
| log in | `kf_sdk_client_login` | `login(name, secret)` | `Login(name, secret)` | `login(name, secret)` | `Login(name, secret)` |
| join the lobby | `kf_sdk_client_lobby_join` | `lobby_join()` | `LobbyJoin()` | `lobby_join()` | `LobbyJoin()` |
| read the lobby | `kf_sdk_client_lobby_status` | `lobby_status()` | `LobbyStatus()` | `lobby_status()` | `LobbyStatus()` |
| read a match | `kf_sdk_client_match_state` | `match_state(match_id)` | `MatchState(matchId)` | `match_state(match_id)` | `MatchState(matchId)` |
| open a stream | `kf_sdk_client_open_stream` | `open_stream(match_id)` | `OpenStream(matchId)` | `open_stream(match_id)` | `OpenStream(matchId)` |
| send a command | `kf_sdk_client_send_command` | `send_command(command, seq)` | `SendCommand(command, seq)` | `send_command(command, seq)` | `SendCommand(command, seq)` |
| poll a frame | `kf_sdk_stream_next` | `stream.next(timeout_ms)` | `stream.Next(timeoutMs)` | `stream.next(timeout_ms)` | `stream.Next(timeoutMs)` |
| stream by callback | `kf_sdk_stream_open_cb` | `stream.open_callback(fn)` | `stream.OpenCallback(fn)` | `stream.open_callback(fn)` | `stream.OpenCallback(fn)` |
| a state as JSON | `kf_sdk_match_state_to_json` | `match_state_to_json(state)` | `MatchStateToJson(state)` | `match_state_to_json(state)` | `MatchStateToJson(state)` |
| a frame as JSON | `kf_sdk_frame_to_json` | `frame_to_json(frame)` | `FrameToJson(frame)` | `frame_to_json(frame)` | `FrameToJson(frame)` |

**Both stream styles ship.** The polling form (`next`) and the callback form
(`open_callback`) are always available, in every language — the ABI has both, and the wrappers
do not pick a favourite.

**The commands** are the ABI's `kf_sdk_command`: `MOVE`, `TURN_LEFT`, `TURN_RIGHT`, `HIT_MAIN`,
`HIT_OFF`. Each wrapper exposes them as its own enum with the same member names.

**The error.** The ABI's `kf_sdk_status` becomes:

| ABI status | Python | C# | Rust | Go |
|---|---|---|---|---|
| `KF_SDK_OK` | `SdkErrorCode.OK` | `SdkErrorCode.Ok` | `ErrorCode::Ok` | `ErrCodeOK` |
| `KF_SDK_ERR_TRANSPORT` | `SdkErrorCode.TRANSPORT` | `SdkErrorCode.Transport` | `ErrorCode::Transport` | `ErrCodeTransport` |
| `KF_SDK_ERR_HTTP_STATUS` | `SdkErrorCode.HTTP_STATUS` | `SdkErrorCode.HttpStatus` | `ErrorCode::HttpStatus` | `ErrCodeHTTPStatus` |
| `KF_SDK_ERR_CRYPTO` | `SdkErrorCode.CRYPTO` | `SdkErrorCode.Crypto` | `ErrorCode::Crypto` | `ErrCodeCrypto` |
| `KF_SDK_ERR_PROTOCOL` | `SdkErrorCode.PROTOCOL` | `SdkErrorCode.Protocol` | `ErrorCode::Protocol` | `ErrCodeProtocol` |
| `KF_SDK_ERR_TIMEOUT` | `SdkErrorCode.TIMEOUT` | `SdkErrorCode.Timeout` | `ErrorCode::Timeout` | `ErrCodeTimeout` |
| `KF_SDK_ERR_CONFLICT` | `SdkErrorCode.CONFLICT` | `SdkErrorCode.Conflict` | `ErrorCode::Conflict` | `ErrCodeConflict` |
| `KF_SDK_ERR_UNAUTHORISED` | `SdkErrorCode.UNAUTHORISED` | `SdkErrorCode.Unauthorised` | `ErrorCode::Unauthorised` | `ErrCodeUnauthorised` |
| `KF_SDK_ERR_NOT_FOUND` | `SdkErrorCode.NOT_FOUND` | `SdkErrorCode.NotFound` | `ErrorCode::NotFound` | `ErrCodeNotFound` |
| `KF_SDK_ERR_OUT_OF_MEMORY` | `SdkErrorCode.OUT_OF_MEMORY` | `SdkErrorCode.OutOfMemory` | `ErrorCode::OutOfMemory` | `ErrCodeOutOfMemory` |

The error type carries the status code, the HTTP status and the message in every language.

## How each wrapper finds the library

The shared library is `kf_sdk_c` — `libkf_sdk_c.dylib` on macOS, `libkf_sdk_c.so` on Linux,
`kf_sdk_c.dll` on Windows.

| Language | How it loads | Override |
|---|---|---|
| Python | `ctypes.CDLL` on a name resolved from `KF_SDK_LIBRARY`, else the platform name, else the SDK build directory | the `KF_SDK_LIBRARY` environment variable |
| C# | `NativeLibrary.Load` through a `DllImportResolver` | the `KF_SDK_LIBRARY` environment variable |
| Rust | `libloading` at runtime | the `KF_SDK_LIBRARY` environment variable |
| Go | cgo links the library at build time | `CGO_LDFLAGS` |

The environment variable wins everywhere, so a developer can point a wrapper at a freshly built
library without touching the code.

## The test surface every wrapper has

No live server is needed, so the suites run anywhere:

1. **`abi_version()` is at least 1.**
2. **A client opens and closes.** A config pointing at a closed port still opens — the client is
   lazy about the network.
3. **A transport failure is a transport failure.** A call against `http://127.0.0.1:1` (a port
   nothing listens on) reports the transport status, not a generic one.
4. **The struct layout matches the ABI.** The wrapper asserts the offset of a few fields of
   `kf_sdk_match_state` and `kf_sdk_frame`, so a layout change in the C header fails the test
   instead of corrupting memory.
5. **The JSON escape hatch round-trips.** A state built in the wrapper goes out as JSON and the
   fields come back as they went in.
6. **The command enum matches.** `MOVE` is 0, `HIT_OFF` is 4, and the names line up.
7. **The error mapping is complete.** Every ABI status has a name in the wrapper's enum.

## The layout

```
kf.sdk/wrappers/
├── README.md          # what the four wrappers are, how to build and use them
├── python/            # the kf_sdk Python package
│   ├── pyproject.toml
│   ├── src/kf_sdk/{__init__.py,_ffi.py,models.py,client.py,errors.py}
│   └── tests/test_kf_sdk.py
├── dotnet/            # the Kf.Sdk C# library
│   ├── Kf.Sdk/Kf.Sdk.csproj
│   ├── Kf.Sdk/{NativeMethods.cs,Types.cs,Client.cs,Stream.cs,Errors.cs}
│   └── Kf.Sdk.Tests/Kf.Sdk.Tests.csproj
├── rust/              # the kf-sdk crate
│   ├── Cargo.toml
│   ├── build.rs
│   ├── src/{lib.rs,ffi.rs,types.rs,client.rs,error.rs}
│   └── tests/wrapper.rs
└── go/                # the kf-sdk Go module
    ├── go.mod
    ├── kf_sdk.go
    ├── types.go
    ├── client.go
    └── client_test.go
```

## The tasks

Each task is one wrapper, and each task ends with the wrapper's own test suite green.

### Task 1: The Python wrapper

`kf.sdk/wrappers/python/` — a `kf_sdk` package built on `ctypes`.

- `pyproject.toml` — the package metadata, `requires-python = ">=3.11"`, no runtime dependencies
  (`ctypes` is in the standard library). `pytest` is the only extra, and only for the tests.
- `src/kf_sdk/_ffi.py` — the `ctypes` declarations: every struct as a `ctypes.Structure` with
  `_fields_` in the ABI's order, every function as a `CFUNCTYPE` prototype with `argtypes` and
  `restype` set. **The field order and the types must match the C header exactly** — this is
  where a layout mistake becomes memory corruption.
- `src/kf_sdk/errors.py` — `SdkErrorCode` (an `IntEnum`) and `SdkError(Exception)` with
  `.code`, `.http_status` and `.message`.
- `src/kf_sdk/models.py` — `Config`, `Session`, `Position`, `Fighter`, `Bonus`, `MatchState`,
  `Event`, `Frame`, `LobbyPlayer`, `LobbyStatus`, `LobbyJoin`, `Command`. Each one converts
  to and from the ABI struct. The `char[N]` fields become `str` (decoded, NUL-trimmed) and the
  `int` flags become `bool`.
- `src/kf_sdk/client.py` — `Client` with the operations above, and `Stream` with `next()` and
  `open_callback()`.
- `tests/test_kf_sdk.py` — the seven checks from the test surface above.

The library is found through `KF_SDK_LIBRARY`, else the platform name, else the SDK build
directory next to the package.

### Task 2: The C# wrapper

`kf.sdk/wrappers/dotnet/` — a `Kf.Sdk` class library (net10.0) that P/Invokes the ABI.

- `Kf.Sdk/NativeMethods.cs` — the `[DllImport]` declarations, with
  `[LibraryImport]`-style marshalling where the struct arguments are passed by pointer. The
  `char[N]` fields become `[MarshalAs(UnmanagedType.ByValTStr, SizeConst = N)] string`.
- `Kf.Sdk/Types.cs` — the public structs and enums, each with a `ToNative()` / `FromNative()`
  conversion.
- `Kf.Sdk/Client.cs` — `Client : IDisposable` and `Stream : IDisposable`.
- `Kf.Sdk/Errors.cs` — `SdkErrorCode` and `SdkException`.
- `Kf.Sdk.Tests/` — an xUnit project with the seven checks.

The library is resolved by a `NativeLibrary.SetDllImportResolver` that reads `KF_SDK_LIBRARY`
first and falls back to the platform name — that is what makes the same assembly work on
macOS, Linux and Windows.

### Task 3: The Rust wrapper

`kf.sdk/wrappers/rust/` — a `kf-sdk` crate.

- `Cargo.toml` — `libloading` for the runtime load, `thiserror` for the error type, `serde_json`
  for the JSON escape hatch's round-trip test. `bindgen` as a build-dependency.
- `build.rs` — runs `bindgen` over `kf.sdk/include/kf/sdk/c/kf_sdk.h` and writes the bindings
  into `OUT_DIR`. `bindgen` needs libclang: the build prints where it looked when it cannot
  find one, and the crate's readme says how to point at it (`LIBCLANG_PATH`, or `llvm-config`
  on the PATH).
- `src/ffi.rs` — the generated bindings plus the `#[repr(C)]` layouts for the structs bindgen
  cannot express as arrays of structs (the fixed `char[N][M]` fields).
- `src/types.rs`, `src/client.rs`, `src/error.rs` — the safe layer. The crate never leaks a raw
  pointer: `Client` owns the handle and drops it, `Stream` owns its handle and drops it.
- `tests/wrapper.rs` — the seven checks.

The crate loads the library at runtime through `libloading`, so `cargo build` never needs the
native library to be present.

### Task 4: The Go wrapper

`kf.sdk/wrappers/go/` — a Go module.

- `go.mod` — module `kf.sdk/wrappers/go`, Go 1.22 or newer.
- `kf_sdk.go` — the cgo preamble. It includes the C header directly (cgo compiles it) and
  declares the `#cgo LDFLAGS` for the library. The link path must be overridable:
  `CGO_LDFLAGS="-L/path/to/kf.sdk/build -lkf_sdk_c" go test ./...`.
- `types.go` — the Go structs. **Go's cgo maps a C struct by value, so the Go structs must have
  the identical field order and types** — including the `[8][32]byte` arrays, which become
  `[8][32]byte` too.
- `client.go` — `Client` and `Stream` with `Close()` and the `runtime.SetFinalizer` that closes
  a handle the caller forgot.
- `client_test.go` — the seven checks.

Go's `error` is the idiomatic carrier: the wrapper returns a `*SdkError` that implements
`error`, so `errors.As` finds it.

### Task 5: The wrapper readme and the shared examples

- `kf.sdk/wrappers/README.md` — what the four wrappers are, the table of the shared API, how to
  build each one, how to point it at a library, and the seven-check test surface.
- A short example bot in each language — the same bot: open a client, log in, join the lobby,
  read the match state, send a command, read a frame. The four examples are the proof that the
  API really is the same in all four languages.

## The global constraints

- **No wrapper re-implements the protocol.** Every call goes through the ABI.
- **The wrappers never log.** No `print`, no `Console.WriteLine`, no `println!`, no `fmt.Println`
  — except in the examples, where printing is the point.
- **No secret in a message.** A wrapper's error message is the ABI's message, which never
  carries a secret, a seed or a JWT. The wrappers must not add the secret to it.
- **The tests do not need a server.** No test may reach the network beyond a closed port.
- **The style follows the host language:** 4-space indent and single quotes in Python and Rust,
  standard C# conventions in C#, `gofmt` in Go.

## What a wrapper task delivers

- The wrapper's source under `kf.sdk/wrappers/<language>/`.
- The wrapper's own test suite, green.
- The commands that build and test it, in the task report.
- An entry in `kf.sdk/wrappers/README.md` — added in Task 5, not in the wrapper tasks.
