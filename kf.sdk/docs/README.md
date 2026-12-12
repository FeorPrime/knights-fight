# kf.sdk — usage documentation

The C++ library of the KnightFight protocol.

`kf.sdk` owns the **protocol half** of the game: the vocabulary of the wire format, the
configuration of the API, the crypto primitives of the handshake, the HTTP transport, the
event stream, the models of the match state and the UDP packet.

It is a **protocol** library, not a bot framework. There is no event loop, no strategy
interface and no rules mirror: the SDK carries the protocol, the bot decides what to do
with it.

## Where to start

| Page | What it covers |
|---|---|
| [getting-started.md](getting-started.md) | Building the library, linking it, the ports, running the tests |
| [Build from source](build-from-source.md) | Build and install the SDK on macOS, Windows and Linux |
| [client.md](client.md) | **`kf::Client`** — the facade a bot uses: login, lobby, match, commands |
| [configuration.md](configuration.md) | `kf::Config` — the API URL and the endpoints derived from it |
| [errors.md](errors.md) | `kf::Error`, `kf::Result<T>` and the error codes |
| [protocol.md](protocol.md) | The vocabulary (`kf::Command` and friends) and the models of the match state |
| [crypto.md](crypto.md) | Base32, Base64, TOTP, RSA, AES-GCM and the JWT subject |
| [http.md](http.md) | `kf::http::IHttpClient`, the SSE reader and the event stream |
| [udp.md](udp.md) | `kf::UdpPacket` and the UDP transport |
| [c-abi.md](c-abi.md) | **The C ABI** — the shared library a bot in another language loads |
| [wrappers.md](wrappers.md) | **The wrappers** — the same ABI in Python, C#, Rust and Go |
| [status.md](status.md) | **What is not built yet**, and the known gaps |
| [kf-sdk-usage-guide.pptx](kf-sdk-usage-guide.pptx) | The same story as a slide deck, for showing the library to somebody |
| [Game rules](rules.md) | Turns, equipment, bonuses and victory conditions |
| [Game rules presentation](kf-game-rules.pptx) | Illustrated walkthrough of the rules |
| [Game rules presentation (Russian)](kf-game-rules.ru.pptx) | Russian edition of the illustrated rules |
| [kf-sdk-usage-guide.ru.pptx](kf-sdk-usage-guide.ru.pptx) | The same deck in Russian — the same slides and code, the prose translated |

## What the library offers today

| Area | Header | What it gives you |
|---|---|---|
| Errors | `kf/sdk/Error.hpp` | `kf::Error`, `kf::Result<T>`, `kf::ErrorCode` |
| Configuration | `kf/sdk/Config.hpp` | `kf::Config` — the API URL and the seven endpoints |
| Vocabulary | `kf/sdk/Enums.hpp` | `Direction`, `MainWeapon`, `OffhandItem`, `BonusType`, `Command` |
| Models | `kf/sdk/Models.hpp` | The match state, the event frame, the lobby, the session |
| **The facade** | `kf/sdk/Client.hpp` | `kf::Client` — one object: config, transports, session |
| **The clients** | `kf/sdk/AuthClient.hpp`, `LobbyClient.hpp`, `MatchClient.hpp`, `MatchStream.hpp`, `CommandClient.hpp` | the handshake, the long poll, the stream, the signed UDP command |
| Crypto | `kf/sdk/crypto/*.h` | Base32, Base64, TOTP/HOTP, RSA-OAEP, AES-256-GCM, the JWT subject |
| HTTP | `kf/sdk/http/*.hpp` | `IHttpClient` / `CprHttpClient`, the SSE parser, `IEventStream` / `CprEventStream` |
| UDP | `kf/sdk/UdpPacket.hpp`, `kf/sdk/udp/*.hpp` | `kf::UdpPacket` and `IUdpClient` / `UdpClient` |
| The C ABI | `kf/sdk/c/kf_sdk.h` | the plain structs and the `kf_sdk_*` functions of the shared library |
| The wrappers | `kf.sdk/wrappers/` | the same ABI in Python (`ctypes`), C# (P/Invoke), Rust (`libloading`) and Go (cgo) |

**Not there yet:** the shared example bots. The C ABI runs on `kf::Client`, and the
package installs with `cmake --install` — see [getting-started.md](getting-started.md).
See [status.md](status.md) — the pages above describe what the code does **today**, not what
it is going to do.

## The conventions of the library

These hold everywhere in the SDK and are worth knowing before you read the API.

- **C++23.** `std::expected`, `std::span`, `std::byte`, `std::format`.
- **Three namespaces.** `kf` for the core, `kf::crypto` for the crypto primitives,
  `kf::http` for the transport.
- **No exception crosses a public boundary.** Every public call that can fail returns
  `kf::Result<T>` — the crypto primitives included; see [crypto.md](crypto.md).
- **The SDK never writes to stdout or stderr.** A caller decides what to print.
- **`Error::message` is safe to log.** It never carries a secret, a seed, a JWT or a
  decrypted payload.
- **The models keep the wire strings.** A weapon the SDK does not know is a string, not a
  parse error — see [protocol.md](protocol.md).
- **No public header includes `cpr/cpr.h`.** cpr stays in the implementation files.

## The layout

```
kf.sdk/
├── include/kf/sdk/      # the public C++ API
│   ├── Error.hpp        #   the error vocabulary
│   ├── Config.hpp       #   the API URL and the endpoints
│   ├── Enums.hpp        #   the vocabulary of the wire format
│   ├── Models.hpp       #   the models of the match state
│   ├── Client.hpp       #   the facade - login once, then fight
│   ├── AuthClient.hpp   #   the encrypted handshake
│   ├── LobbyClient.hpp  #   the long poll and the queue
│   ├── MatchClient.hpp  #   the state and the stream's factory
│   ├── MatchStream.hpp  #   the frames of one match
│   ├── CommandClient.hpp#   the TOTP-signed UDP command
│   ├── UdpPacket.hpp    #   the game command packet
│   ├── crypto/          #   Base32, Base64, TOTP, RSA, AES-GCM
│   ├── http/            #   the HTTP transport and the event stream
│   ├── udp/             #   IUdpClient / UdpClient
│   └── c/               #   the C ABI - the seam for the other languages
├── src/                 # the implementation
│   └── cabi/            #   the C ABI's own translation unit
├── wrappers/            # the wrappers of the C ABI
│   ├── python/          #   the kf_sdk package, on ctypes
│   ├── dotnet/          #   the Kf.Sdk library, on P/Invoke
│   ├── rust/            #   the kf-sdk crate, on libloading
│   └── go/              #   the kfsdk module, on cgo
├── tests/               # the tests, each with its own main()
├── docs/                # this documentation
└── cmake/FetchDeps.cmake # cpr and nlohmann-json are fetched here
```

## How the pieces fit together

A fight, seen from the SDK, is a sequence of steps. `kf::Client` runs the
whole sequence; the clients behind it are public for a different composition.

1. **Configure** — `kf::Config` knows where the API is.
   → [configuration.md](configuration.md)
2. **Handshake** — fetch the server's public key, encrypt the payload with
   RSA-OAEP-SHA256, decrypt the answer with AES-256-GCM, read the OTP seed.
   → `kf::AuthClient::login` · [client.md](client.md)
3. **Lobby** — wait for an opponent, read who is waiting.
   → `kf::LobbyClient::join` / `status` · [client.md](client.md)
4. **Match** — read the state, follow the stream.
   → `kf::MatchClient` / `kf::MatchStream` · [client.md](client.md)
5. **Commands** — sign the command with a TOTP and send it over UDP.
   → `kf::CommandClient` · [udp.md](udp.md) and [crypto.md](crypto.md)

A bot that is not written in C++ reaches all of this through the **C ABI** — the shared
library with the plain structs and the `kf_sdk_*` functions.
→ [c-abi.md](c-abi.md)

The **wrappers** put the same ABI into a language's own types: Python, C#, Rust and Go.
→ [wrappers.md](wrappers.md)

## A note on the API

The pages here describe the code as it is written. Where a name, a signature or a behaviour
in this documentation and the headers in `include/kf/sdk/` disagree, **the headers are
right** — they are the code, and they can be changed faster than prose can. Where a
documented behaviour and the *behaviour of the code* disagree, the code is right too, and
the gap is listed in [status.md](status.md).
