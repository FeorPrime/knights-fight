# The facade — `kf::Client`

`kf::Client` is the entry point a bot uses. It owns the configuration, the two
transports and the session, so a bot logs in once and then fights:

```cpp
#include "kf/sdk/Client.hpp"

int main() {
    kf::Client client{kf::Config{}};          // http://localhost:5000/api, UDP 5050

    auto login = client.login("my-bot", "my-secret");
    if (!login) {
        std::cerr << login.error().message << '\n';
        return 1;
    }

    auto joined = client.joinLobby();          // the long poll, up to 60 s
    if (!joined) { /* 408 is Timeout, 409 Conflict, ... */ }
    if (joined->matchId.empty()) { /* still waiting */ }

    auto state = client.matchState(joined->matchId);
    auto stream = client.openStream(joined->matchId);

    stream->onFrame([](const kf::MatchEventFrame& frame) {
        // frame.state is the whole board; frame.events is this turn
    });

    client.sendCommand(kf::Command::Move);
}
```

## The operations

| Call | What it does |
|---|---|
| `createChallenger(name, secret)` | Registers a challenger; answers with its id |
| `login(name, secret)` | The encrypted handshake; keeps the session |
| `joinLobby(isReady = true)` | The long poll; `false` marks the challenger unready |
| `joinLobbyWithToken(jwt, isReady)` | The same poll for a caller that only has a JWT |
| `lobbyStatus()` | The waiting count, the queue and every player |
| `matchState(matchId)` | One snapshot of a match |
| `openStream(matchId)` | A `MatchStream`; the caller owns it |
| `sendCommand(command, seq)` | One command as the logged-in challenger |
| `sendCommandAs(name, seedOrCode, command, seq)` | One command as any challenger |
| `session()` | The session of the last successful login |

Every call answers with `kf::Result<T>` — `std::expected<T, kf::Error>`. The
session carries the challenger's **name**, its JWT and its OTP seed; the UDP
packet is signed with the name and the seed, never with the token. The session also carries
the UDP host advertised by login, and the facade applies it to the command client.

## The session is the token

`joinLobby` and `sendCommand` need a session and refuse with
`ErrorCode::Unauthorised` when there is none. `login` installs it; a failed
login leaves the previous one in place. `joinLobbyWithToken` is the exception:
it takes the bearer token as an argument, because pressing *ready* with a JWT
does not need the OTP seed.

## The stream

`MatchStream` reads the Server-Sent Events connection on a thread of its own
and hands every parsed frame to two consumers:

- `onFrame(handler)` — the callback runs on the reader thread, so it must not
  block for long;
- `poll(timeout)` — waits for a frame from the same queue. An empty optional
  means the wait expired; an error means the stream ended badly.

`finished()` says whether the stream has ended, cleanly or not. `close()`
stops it; a stream blocked on the network may take until the transfer ends.
A frame that does not parse is dropped, never fatal — the state endpoint is
still there.

```cpp
auto stream = client.openStream(matchId);
while (true) {
    auto frame = (*stream)->poll(std::chrono::seconds(5));
    if (!frame) { std::cerr << frame.error().message; break; }
    if (!(*stream)->finished()) continue;
    break;
}
```

## The clients behind it

The facade composes four public clients, and a caller who wants a different
composition can use them directly:

| Client | What it owns |
|---|---|
| `kf::AuthClient` | the public key, the sealed envelope, the session |
| `kf::LobbyClient` | the long poll and the queue status |
| `kf::MatchClient` | the state endpoint and the stream's factory |
| `kf::CommandClient` | the TOTP and the UDP transport |

The transports are seams: pass an `IHttpClient` / `IUdpClient` to the
constructor and the clients run against a fake. The SDK never prints, and no
message carries a secret, a seed or a JWT.
After login, the session contains `udpHost`, copied from the API's `resultValue.udp_host` field. The facade applies this host to its UDP command client before `sendCommand` runs. An explicit bot `udpHost` configuration remains an override.
