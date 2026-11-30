# Status: what is built, what is not

This page is the honest map of the library. **The code is the truth**; where this page and
the code disagree, the code wins.

_Last verified against the code: 2026-12-01. All thirteen C++ test executables and all four
wrapper suites pass on macOS; no Windows build has been run (gap 8). The plan index is
[`docs/superpowers/plans/README.md`](../../docs/superpowers/plans/README.md)._

## What exists today

| Area | Header | Tests |
|---|---|---|
| The error vocabulary | `kf/sdk/Error.hpp` | `test_sdk` |
| The configuration | `kf/sdk/Config.hpp` | `test_sdk` |
| The vocabulary of the wire format | `kf/sdk/Enums.hpp` | `test_enums` |
| The models and the parsing | `kf/sdk/Models.hpp` | `test_models` |
| The UDP packet | `kf/sdk/UdpPacket.hpp` | — |
| The crypto primitives | `kf/sdk/crypto/*.h` | `test_otp` |
| The HTTP transport and the event stream | `kf/sdk/http/*.hpp` | `test_sse` |
| The UDP transport | `kf/sdk/udp/*.hpp` | `test_udp` |
| The facade and the clients | `kf/sdk/Client.hpp`, `AuthClient.hpp`, `LobbyClient.hpp`, `MatchClient.hpp`, `MatchStream.hpp`, `CommandClient.hpp` | `test_client`, `test_auth`, `test_lobby`, `test_match`, `test_stream`, `test_command` |
| The C ABI | `kf/sdk/c/kf_sdk.h` | `test_cabi` |
| The Python wrapper | `kf.sdk/wrappers/python` | `pytest tests` |
| The C# wrapper | `kf.sdk/wrappers/dotnet` | `dotnet test` |
| The Rust wrapper | `kf.sdk/wrappers/rust` | `cargo test` |
| The Go wrapper | `kf.sdk/wrappers/go` | `go test ./...` |

Thirteen test executables, each with its own `main()`:

```shell
./kf.sdk/build/test_sdk
./kf.sdk/build/test_enums
./kf.sdk/build/test_models
./kf.sdk/build/test_otp
./kf.sdk/build/test_sse
./kf.sdk/build/test_cabi
./kf.sdk/build/test_udp
./kf.sdk/build/test_auth
./kf.sdk/build/test_lobby
./kf.sdk/build/test_match
./kf.sdk/build/test_stream
./kf.sdk/build/test_command
./kf.sdk/build/test_client
```

And the four wrappers, each with its own suite:

```shell
cd kf.sdk/wrappers/python && python3 -m pytest tests
cd kf.sdk/wrappers/dotnet && dotnet test Kf.Sdk.Tests/Kf.Sdk.Tests.csproj
cd kf.sdk/wrappers/rust && cargo test --offline
cd kf.sdk/wrappers/go && go test ./...
```

## What is NOT built yet

The SDK is a client and an installable package now. What remains:

| Missing | What it would give | Planned in |
|---|---|---|
| **The shared example bots** | one short bot per language, the same one four times | the wrappers plan, Task 5 |

`cmake --install` produces the package `kf.sdk` with the targets `kf::sdk` and
`kf::sdk_c`; `kf.sdk/tests/consumer/` builds against it. See
[getting-started.md](getting-started.md).

The facade exists: a bot can log in, wait in the lobby, read a match, follow
its stream and send signed commands through `kf::Client` without assembling
the primitives itself. See [client.md](client.md).

The C ABI is a thin layer over `kf::Client`: registration, login, lobby, match
state, UDP commands and the event stream (`kf::MatchStream`) all run through the
facade. The ABI holds no session, socket or HTTP client of its own.

## The known gaps in what does exist

These are real, and they are listed here rather than hidden.

### 1. The crypto primitives use `kf::Error`

Closed. `kf::crypto::*` answers with `kf::Result<T>` like the rest of the SDK: a primitive
that fails reports `ErrorCode::Crypto`, a malformed JWT `ErrorCode::Protocol`. `test_otp`
checks both.

### 2. `UdpPacket`'s `from_json` can throw

`kf::UdpPacket::fromJson` catches everything and answers with `kf::Result<UdpPacket>`. But
the `from_json` function it uses is a public friend in the header and calls `j.at(...)`, so
calling nlohmann's `get<>` on a packet directly **throws**:

```cpp
const auto json = nlohmann::json::parse(body);
const auto packet = json.get<kf::UdpPacket>();   // throws on a malformed packet
```

The models do not have this problem — their `from_json` is best-effort and cannot throw.
The packet's should be made the same way.

### 3. The lobby has no public parser

`LobbyJoin`, `LobbyPlayer` and `LobbyStatus` are plain structs.
`LobbyClient::status()` parses the status payload, but there is still no
public `parseLobbyStatus` beside `parseMatchState`, so a caller that reads the
lobby without the client has to parse it by hand.

### 4. `Config` does not normalise the base URL

A trailing slash produces a double slash in every endpoint. See
[configuration.md](configuration.md).

### 5. `errorCodeForStatus` maps a 2xx to `HttpStatus`

The function only knows the statuses that are failures. **Check for success before you
map.** See [errors.md](errors.md).

### 6. The two parser groups differ in whitespace handling

`parseDirection` and friends compare the text exactly (ignoring the case), so
`parseDirection("North ")` is empty. `parseCommand` is lenient about whitespace, so
`parseCommand(" move ")` is `Move`. The difference is deliberate, but it is a difference.

### 7. The default bearer-token argument lives only on the interface

`IHttpClient::get` and `IHttpClient::post` declare the bearer token with a default of
`{}`. **The overrides in `CprHttpClient` do not repeat it**, and a default argument is not
inherited by an override — so a call on a `CprHttpClient` object needs the argument spelled
out, while a call through `IHttpClient` may leave it out:

```cpp
kf::http::CprHttpClient cpr;
cpr.get(url);        // does NOT compile
cpr.get(url, {});    // compiles
```

The fix is to repeat the defaults in the overrides.

### 8. The Windows build is unverified

The SDK builds and its tests pass on macOS. **No Windows build has been run.** Two things
are known and neither has been exercised:

- cpr is built **static**, so the artifact imports libcurl and OpenSSL rather than
  `cpr.dll`.
- cpr 1.10.5 never defines `CURL_STATICLIB` — the macro libcurl's `curl.h` keys on. With a
  **dynamic** libcurl (vcpkg's default triplet) that is right; with a **static** libcurl
  (vcpkg's `x64-windows-static` triplet) the headers would ask for `dllimport` symbols the
  static library does not export, and the link would fail.

Nothing in this repository pins the Windows triplet, so the static case is a risk nobody
has taken yet.

### 9–11. C ABI protocol and lobby parsing

Closed. Registration, login, lobby reads and joins, match state, UDP commands and
the event stream share the facade implementations; the ABI translates the
structs and the status codes only. A public `parseLobbyStatus` remains open (gap 3).

Two behaviours of the stream follow the facade now:

- A stream that ends with an HTTP status reports the code of that status
  (`KF_SDK_ERR_NOT_FOUND` for a 404, `KF_SDK_ERR_UNAUTHORISED` for a 401/403)
  instead of a blanket `KF_SDK_ERR_HTTP_STATUS`; the error callback carries the
  same code instead of always `KF_SDK_ERR_TRANSPORT`.
- `kf_sdk_stream_close` silences the callbacks and makes the next
  `kf_sdk_stream_next` answer `KF_SDK_ERR_TIMEOUT`, but a `kf_sdk_stream_next`
  already waiting runs to its own timeout.

### 12. A long value is cut without a word

The ABI's strings are fixed buffers, so a name longer than its buffer is truncated at the
end — and the ABI cannot report it: the count fields count the *entries*, not the length
of a string. A caller that needs the full text reads the JSON instead.

### 13. Three wrappers declare the structs by hand

The Python, C# and Rust wrappers spell the ABI's structs out field by field — the field
order, the types and the sizes. Go is the exception: cgo includes the C header and the Go
structs are converted from the C structs, so its layout is cgo's.

A change in the C header has to be mirrored in the three wrappers. The layout check in each
suite catches a mismatch: the size and the offsets of `kf_sdk_match_state` and `kf_sdk_frame`
are compared against the numbers the C compiler reports, so a header that moves a field
fails the test instead of corrupting memory. The Rust FFI is hand-written because bindgen
was not available; bindgen would remove that duplication.

## Where the work is planned

| Plan | Covers | Status (2026-11-30) |
|---|---|---|
| `docs/superpowers/plans/2026-11-27-kf-sdk-library.md` | the library, Tasks 1–14 | Tasks 1–14 done |
| `docs/superpowers/plans/2026-11-28-kf-sdk-language-wrappers.md` | the Python, C#, Rust and Go wrappers | Tasks 1–4 done; Task 5's README done, the shared example bots open |
| `docs/superpowers/plans/2026-11-27-kf-client-sdk-migration.md` | moving the desktop client onto the SDK | done — the CLI runs on `kf::Client` |

The design the three plans implement is
`docs/superpowers/specs/2026-11-27-kf-sdk-design.md`.
