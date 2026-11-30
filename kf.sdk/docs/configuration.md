# Configuration

`kf::Config` knows where the API lives and where the game protocol listens.

```cpp
#include "kf/sdk/Config.hpp"
```

## The shape of it

```cpp
struct Config {
    std::string udpHost{"127.0.0.1"};
    int udpPort{5050};

    std::string publicKeyUrl;
    std::string loginUrl;
    std::string challengerUrl;
    std::string lobbyUrl;
    std::string lobbyStatusUrl;
    std::string matchStateUrl;   // holds the literal "{id}"
    std::string matchStreamUrl;  // holds the literal "{id}"

    Config();
    explicit Config(std::string baseUrl);
    [[nodiscard]] auto baseUrl() const -> const std::string&;
    void setBaseUrl(std::string baseUrl);
    [[nodiscard]] auto matchStateUrlFor(const std::string& matchId) const -> std::string;
    [[nodiscard]] auto matchStreamUrlFor(const std::string& matchId) const -> std::string;
};
```

## The defaults

The default constructor derives every endpoint from the development base URL
`http://localhost:5000/api`:

| Field | Default |
|---|---|
| `udpHost` | `127.0.0.1` |
| `udpPort` | `5050` |
| `publicKeyUrl` | `http://localhost:5000/api/auth/public-key` |
| `loginUrl` | `http://localhost:5000/api/auth/login` |
| `challengerUrl` | `http://localhost:5000/api/challenger` |
| `lobbyUrl` | `http://localhost:5000/api/lobby` |
| `lobbyStatusUrl` | `http://localhost:5000/api/lobby/status` |
| `matchStateUrl` | `http://localhost:5000/api/match/{id}/state` |
| `matchStreamUrl` | `http://localhost:5000/api/match/{id}/stream` |

These are the server's own routes — the ones `kf.api/Infrastructure/ApiMap.cs` defines. The
SDK does not invent URLs; it derives the ones the API actually serves.

## The base URL is private on purpose

`baseUrl_` is private and `baseUrl()` only reads it. The endpoints are **derived** from it,
so a caller that changed the base behind the SDK's back would leave every endpoint pointing
at the old server. `setBaseUrl()` re-derives them instead:

```cpp
kf::Config config;                  // http://localhost:5000/api
config.setBaseUrl("https://game.example.com/api");
config.baseUrl();                   // "https://game.example.com/api"
config.matchStateUrl;               // "https://game.example.com/api/match/{id}/state"
```

The constructor takes a base URL too, for the same reason:

```cpp
const kf::Config config("https://game.example.com/api");
```

## The endpoints are public — override single ones

The seven endpoint URLs stay public, because the desktop client overrides single endpoints
on purpose (`--login-url`, `--match-state-url`, …). Writing to one of them is allowed and
takes effect:

```cpp
kf::Config config;
config.matchStateUrl = "https://game.example.com/api/v2/match/{id}/state";
```

Two things to keep in mind when you do:

- **The `{id}` placeholder stays literal.** `matchStateUrlFor` and `matchStreamUrlFor` replace
  it; a URL without it is returned unchanged.
- **Changing one endpoint does not change the others.** `setBaseUrl` re-derives all of them;
  assigning a single field touches only that field.

## The `{id}` placeholder

`matchStateUrlFor` and `matchStreamUrlFor` fill the placeholder by hand:

```cpp
const kf::Config config;
config.matchStateUrlFor("11111111-2222-3333-4444-555555555555");
// "http://localhost:5000/api/match/11111111-2222-3333-4444-555555555555/state"
config.matchStreamUrlFor("abc");
// "http://localhost:5000/api/match/abc/stream"
```

`std::format` is not used for it: it would read `{id}` as a named argument and throw.

## The UDP port

`udpPort` defaults to **5050**, the port the containerised API listens on. A **locally
started** API uses **5051**, because a UDP port has one global namespace and another
process — or a Windows system service — may already own 5050.

```cpp
kf::Config config;
config.udpHost = "127.0.0.1";
config.udpPort = 5051;              // a locally started API
```

Nothing in the SDK connects over UDP yet — see [status.md](status.md) — but the setting is
already in place for the command client.

## Gotchas

- **The base URL is not normalised.** A trailing slash produces a double slash:
  `Config("http://localhost:5000/api/")` derives
  `http://localhost:5000/api//auth/login`. Pass the base URL without the trailing slash.
- **The base URL is the API root, not the server root.** It ends in `/api`, because the
  routes are served under it.
