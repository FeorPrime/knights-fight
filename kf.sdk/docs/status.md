# Status: what is built, what is not

This page is the honest map of the library. **The code is the truth**; where this page and
the code disagree, the code wins.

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
| The C ABI | `kf/sdk/c/kf_sdk.h` | `test_cabi` |
| The Python wrapper | `kf.sdk/wrappers/python` | `pytest tests` |
| The C# wrapper | `kf.sdk/wrappers/dotnet` | `dotnet test` |

Six test executables, each with its own `main()`:

```shell
./kf.sdk/build/test_sdk
./kf.sdk/build/test_enums
./kf.sdk/build/test_models
./kf.sdk/build/test_otp
./kf.sdk/build/test_sse
./kf.sdk/build/test_cabi
```

And the two wrappers, each with its own suite:

```shell
cd kf.sdk/wrappers/python && python3 -m pytest tests
cd kf.sdk/wrappers/dotnet && dotnet test Kf.Sdk.Tests/Kf.Sdk.Tests.csproj
```

## What is NOT built yet

The SDK is **not** yet a client. These are the pieces that turn the primitives into a
usable API — the code that answers "log in, wait for a match, play".

| Missing | What it would give | Planned in |
|---|---|---|
| **`kf::Client`** — the facade | one object that holds the configuration, the HTTP client and the session; `login`, `joinLobby`, `lobbyStatus`, `matchState`, `openStream`, `sendCommand` | the library plan, Task 11 |
| **The auth client** | register a challenger, log in, run the encrypted handshake end to end | the library plan, Task 7 |
| **The lobby client** | the long poll that waits for an opponent, and the lobby status | the library plan, Task 8 |
| **The match client** | the state, the stream, the frames — on top of `IEventStream` | the library plan, Task 9 |
| **The command client** | the UDP transport, the per-command TOTP, the sequence numbers | the library plan, Tasks 6 and 10 |
| **The install and the export** | `cmake --install`, a findable package, the exported targets | the library plan, Task 13 |
| **The Rust and Go wrappers** | the same C ABI in two more languages | a separate plan, `docs/superpowers/plans/2026-11-28-kf-sdk-language-wrappers.md` |

Until the facade exists, a bot has to assemble the pieces itself: the configuration, the
transport, the crypto and the parsing. That is what the examples in this documentation
show.

## The known gaps in what does exist

These are real, and they are listed here rather than hidden.

### 1. The crypto primitives do not use `kf::Error`

`kf::crypto::*` answers with `std::expected<T, std::string>` — a plain message, not the
machine-readable error. The rest of the SDK uses `kf::Result<T>`.

```cpp
const auto code = kf::crypto::OtpService::generateTotp(seed);
code.error();   // a std::string, not a kf::Error
```

The primitives predate the error vocabulary. The fix is mechanical — map the message onto
`ErrorCode::Crypto` — but it is a change in the crypto layer's public signature.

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

### 3. The lobby models have no parser

`LobbyJoin`, `LobbyPlayer` and `LobbyStatus` are plain structs. There is no
`parseLobbyStatus` yet, and `AuthSession` is filled by hand. The task that reads the
lobby's payloads will add them.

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

### 9. The UDP socket lives in the C ABI

The SDK has no UDP transport of its own yet — the packet is there, the socket is not. The
C ABI therefore sends the datagram from its own translation unit
(`src/cabi/kf_sdk.cpp`), with the POSIX and the Winsock branches side by side.

The transport arrives with the library plan's Task 6, and the socket moves into the SDK
with it. Until then the ABI is the only place that talks UDP.

### 10. The session logic is written twice

The C ABI holds the name, the bearer token and the OTP seed of the session, and it runs
the handshake, the lobby and the commands itself — because `kf::Client`, the C++ facade
that is meant to own all of that, is not built yet.

So the same rules live in two places: in the ABI's translation unit and — later — in the
facade. **When the facade arrives, the ABI has to call it instead**, or the two will drift
apart. This is the seam the library plan's Task 11 has to close.

### 11. The lobby is parsed by hand in the ABI

The lobby payloads are read field by field in the C ABI, because the SDK has no
`parseLobbyStatus` (gap 3). The parser belongs in the SDK, where the other models live.

### 12. A long value is cut without a word

The ABI's strings are fixed buffers, so a name longer than its buffer is truncated at the
end — and the ABI cannot report it: the count fields count the *entries*, not the length
of a string. A caller that needs the full text reads the JSON instead.

### 13. The wrappers declare the structs by hand

The Python and the C# wrapper spell the ABI's structs out field by field — the field
order, the types and the sizes. A change in the C header has to be mirrored in both.

The layout check in each suite catches a mismatch: the size and the offsets of
`kf_sdk_match_state` and `kf_sdk_frame` are compared against the numbers the C compiler
reports, so a header that moves a field fails the test instead of corrupting memory.
It is a hand-written duplication, though, and it is the duplication a bindgen-based
Rust wrapper would not have.

## Where the work is planned

| Plan | Covers |
|---|---|
| `docs/superpowers/plans/2026-11-27-kf-sdk-library.md` | the library, Tasks 1–14 |
| `docs/superpowers/plans/2026-11-28-kf-sdk-language-wrappers.md` | the Python, C#, Rust and Go wrappers on the C ABI |
| `docs/superpowers/plans/2026-11-27-kf-client-sdk-migration.md` | moving the desktop client onto the SDK |

The design the three plans implement is
`docs/superpowers/specs/2026-11-27-kf-sdk-design.md`.
