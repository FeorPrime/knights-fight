# kf.sdk — a C++ library for KnightFight bot development

**Date:** 2026-11-27
**Status:** approved, ready for an implementation plan
**Supersedes:** nothing

## 1. Context

KnightFight is a turn-based tactics game: two challengers fight on a shrinking 20×20
battlefield. The server side is `kf.api` (ASP.NET Core) and `kf.game` (the engine); the
desktop client `kf.client` is a C++23 program that implements the **entire** client half of
the protocol:

- the encrypted auth handshake (server RSA public key → RSA-OAEP-SHA256 envelope → JWT + OTP
  seed, plus AES-256-GCM decryption of the response with a client-generated RSA key pair),
- the lobby long-poll (`POST /api/lobby`),
- the match observation endpoints (`GET /api/match/{id}/state`, `GET /api/match/{id}/stream`),
- the UDP game-command protocol (`move`, `turn left`, `turn right`, `hit_main`, `hit_off`),
  signed with a per-challenger TOTP.

That code lives inside a CLI application. Writing a bot today means either duplicating the
protocol implementation or bolting bot logic onto the CLI. Neither is a library.

`kf.sdk` extracts the protocol into a reusable C++ library and adds a stable C ABI on top of
it, so that future bots — in C++ or in any language with an FFI — can be written against one
shared, tested implementation.

### The .NET bot

The repository also carries `kf.bot/` — an automated challenger written in .NET 10, with its
own `AuthClient.cs` and its own copy of the match-state records. It landed while this spec
was being written and it is worth being explicit about the relationship:

- `kf.bot` is a **bot**, not a library. It is written in a different language from the SDK,
  and a .NET process cannot link a C++ static library. It therefore keeps its own protocol
  implementation, and it is not migrated by this work.
- `kf.bot` is the best available evidence of what a bot needs from the protocol, and the
  SDK's surface was checked against it: the match-state fields, the `North`/`East`/`South`/
  `West` directions, the `Sword`/`Spear`/`Bow` weapons, the `Horse`/`Reverse` bonuses and the
  five commands are exactly the set the SDK exposes.
- So "one source of truth" means: **one source of truth for the C++ side.** `kf.sdk` and
  `kf.client` share a single implementation; the .NET bot is a separate language and keeps
  its own.

The C ABI is the seam that would let a .NET bot reuse the SDK later, through P/Invoke. That
is a deliberate follow-up, not part of v1 — a C++ static library in a .NET process needs a
native shim, a marshalling layer and a packaging story that this spec does not attempt.

## 2. Goal

A separate top-level project `kf.sdk/` that provides the protocol primitives a bot needs, and
that `kf.client` links instead of owning that code itself. One source of truth for the wire
protocol on the C++ side (§1 explains the .NET bot's exception).

## 3. Scope

### In scope (v1)

| Capability | What the SDK offers |
|---|---|
| Auth & credentials | server public key fetch, challenger creation, `login()` → `AuthSession { jwt, otpSeed }`, TOTP generation from the seed |
| Lobby | `joinLobby()` — the 60-second long-poll that returns the match id and the opponent — and `lobbyStatus()` |
| Match observation | `matchState(id)`, and `openStream(id)` — the `GET /api/match/{id}/stream` SSE subscription with parsed frames |
| Command sending | `sendCommand()` — building and sending the UDP game-command packet |
| Protocol vocabulary | `Direction`, `MainWeapon`, `OffhandItem`, `BonusType`, `Command` — the enums the wire format uses, with parse/format helpers |

### Out of scope (v1)

- **Bot runner / strategy framework.** No event loop, no `onTurn(state) -> command` interface.
  The bot author owns the loop; the SDK offers primitives and nothing above them.
- **Rules mirror.** No prediction of turn outcomes, no damage/bonus resolution. The SDK does
  not model how the game *plays out* — only how the protocol *looks*.
- **Board renderer.** `kf.client`'s text board stays in `kf.client`.
- **Directory endpoints.** The SDK does not offer the challenger list, the leaderboard or
  the avatar upload. `kf.client` keeps its avatar upload (it is a client feature, not part of
  fighting); the list and the leaderboard stay where they are today — the web UI reads them
  from `GET /api/challenger` and `GET /api/leaderboard`. (`POST /api/challenger` is part of
  the auth handshake and therefore *is* in the SDK.)

## 4. Repository layout

```
kf.sdk/
├── CMakeLists.txt
├── cmake/
│   ├── FetchDeps.cmake          # cpr 1.10.5 + nlohmann_json 3.11.3 — the same pins as kf.client
│   └── kf.sdkConfig.cmake.in
├── include/
│   ├── kf/sdk/                  # the C++ API
│   │   ├── Config.hpp
│   │   ├── Error.hpp
│   │   ├── Enums.hpp
│   │   ├── Models.hpp
│   │   ├── UdpPacket.hpp
│   │   ├── Client.hpp           # the facade
│   │   ├── AuthClient.hpp
│   │   ├── LobbyClient.hpp
│   │   ├── MatchClient.hpp
│   │   ├── MatchStream.hpp
│   │   ├── CommandClient.hpp
│   │   ├── crypto/
│   │   │   ├── Base32.hpp
│   │   │   ├── Base64.hpp
│   │   │   ├── ClientKeyManager.hpp
│   │   │   ├── IRsaEncryptor.hpp
│   │   │   ├── OpensslRsaEncryptor.hpp
│   │   │   ├── AesGcmDecryptor.hpp
│   │   │   └── OtpService.hpp
│   │   └── http/
│   │       ├── IHttpClient.hpp
│   │       ├── CprHttpClient.hpp
│   │       ├── SseClient.hpp
│   │       └── SseOutcome.hpp
│   │   └── udp/
│   │       ├── IUdpClient.hpp
│   │       └── UdpClient.hpp
│   └── kf/sdk/c/                # the C ABI
│       ├── kf_sdk.h             # umbrella header
│       └── kf_sdk_types.h
├── src/                         # implementation, one directory per moved module
│   ├── crypto/  http/  udp/  models/
│   ├── Client.cpp  AuthClient.cpp  LobbyClient.cpp
│   ├── MatchClient.cpp  MatchStream.cpp  CommandClient.cpp
│   └── cabi/                    # the C ABI wrappers
├── tests/                       # standalone executables, one main() each
└── readme.md
```

### Namespace

The C++ API uses a single root namespace `kf` with sub-namespaces only where the moved code
already had a clear one:

| Old (in `kf.client`) | New (in `kf.sdk`) |
|---|---|
| `models::` | `kf::` |
| `services::` | `kf::` |
| `http::` | `kf::http::` |
| `udp::` | `kf::udp::` |
| `crypto::` | `kf::crypto::` |
| `cfg::` (client-side loader) | stays `cfg::` in `kf.client`; the SDK's own config type is `kf::Config` |

The rename is deliberate: a library namespace that is not scoped to the library will collide
with the first bot that has its own `models::`. `kf.client` absorbs the rename in the same
change, so there is never a state where both spellings exist.

The C ABI uses the `kf_sdk_` prefix for every symbol.

## 5. The C++ API

```cpp
namespace kf {

// ---- configuration -------------------------------------------------------

struct Config {
    std::string baseUrl = "http://localhost:5000/api";  // the root every endpoint is derived from
    std::string udpHost = "127.0.0.1";
    int         udpPort = 5050;

    // The resolved endpoints. The URLs are absolute, not paths below the base:
    // a caller that overrides one of them - the desktop client does - must be
    // able to point it anywhere. The default constructor derives them from
    // baseUrl.
    std::string publicKeyUrl;
    std::string loginUrl;
    std::string challengerUrl;
    std::string lobbyUrl;
    std::string lobbyStatusUrl;
    std::string matchStateUrl;   // holds the literal "{id}"
    std::string matchStreamUrl;  // holds the literal "{id}"

    Config();                                  // the development defaults
    explicit Config(std::string baseUrl);      // derived from another base

    [[nodiscard]] auto matchStateUrlFor(const std::string& matchId) const -> std::string;
    [[nodiscard]] auto matchStreamUrlFor(const std::string& matchId) const -> std::string;
};

// ---- results -------------------------------------------------------------

struct Error {
    int         code{};      // an ErrorCode value
    std::string message;     // human-readable, safe to log — never contains a secret
};

template <class T> using Result = std::expected<T, Error>;

enum class ErrorCode {
    Ok = 0,
    Transport,        // the connection itself failed
    HttpStatus,       // the server answered with a status the caller has to look at
    Crypto,           // encryption / decryption / hashing failed
    Protocol,         // a payload did not match the expected shape
    Timeout,          // the server held the request past the wait
    Conflict,         // 409 — e.g. the challenger is already in a live match
    Unauthorised,     // 401 / 403
    NotFound,         // 404
    OutOfMemory,      // the SDK could not allocate what it needed
};
```

### The session

One object carries what a fight needs: the bearer token for the protected endpoints and the
OTP seed the game commands are signed with.

```cpp
struct AuthSession {
    std::string jwt;      // the bearer token
    std::string otpSeed;  // the Base32 seed
};
```

### The facade

A bot logs in once and then fights, so the primary entry point is one object that owns the
configuration, the transports and the session.

```cpp
class Client {
public:
    explicit Client(Config config,
                    std::shared_ptr<http::IHttpClient> http = nullptr,
                    std::shared_ptr<udp::IUdpClient> udp = nullptr);

    // Registers a challenger. The secret is hashed server-side and never stored in the clear.
    Result<std::string> createChallenger(const std::string& name, const std::string& secret);

    // The full handshake: fetch the server key, generate a client key pair, post the
    // sealed envelope, decrypt the answer, keep the JWT and the OTP seed.
    Result<AuthSession> login(const std::string& name, const std::string& secret);

    // The long poll of `POST /api/lobby`. Holds the request for up to 60 s and answers
    // with the match id and the opponent; 408 when no opponent showed up (the caller
    // stays in the ready queue). The JWT of the session is the caller — the body may
    // only repeat the challenger's own name.
    Result<LobbyJoin> joinLobby();

    Result<LobbyStatus> lobbyStatus();

    Result<MatchState> matchState(const std::string& matchId);

    // Opens the SSE stream. The caller owns the returned stream and must close it.
    Result<std::unique_ptr<MatchStream>> openStream(const std::string& matchId);

    // Sends one game command, signed with the TOTP code of the session's seed.
    Result<size_t> sendCommand(Command command, uint32_t sequenceNumber = 1);

    // The same, but for a challenger that is not the logged-in one — the seed may be a
    // raw Base32 seed or a six-digit code.
    Result<size_t> sendCommandAs(const std::string& challengerName,
                                  const std::string& otpSeedOrCode,
                                  Command command,
                                  uint32_t sequenceNumber = 1);

    [[nodiscard]] const std::optional<AuthSession>& session() const;
};
```

### The pieces behind it

The facade is a thin layer over four classes that are public in their own right, so that a
caller who wants a different composition can build one:

```cpp
class AuthClient    { /* createChallenger, login — owns the key manager and the seed cache */ };
class LobbyClient   { /* join, status — needs the session's JWT */ };
class MatchClient   { /* getState, openStream */ };
class CommandClient { /* send — needs the session's seed */ };
```

`LobbyClient`, `MatchClient` and `CommandClient` take the `AuthSession` they work with; the
facade passes the one it holds.

### A minimal bot loop

What the SDK is for, in twenty lines. The bot decides; the SDK carries.

```cpp
#include <kf/sdk/Client.hpp>

int main() {
    kf::Config cfg;                                   // http://localhost:5000/api, udp 5050
    kf::Client client(cfg);

    auto session = client.login("my_bot", "s3cret");
    if (!session) { /* session.error().message */ return 1; }

    auto joined = client.joinLobby();                 // waits up to 60 s
    if (!joined) { /* joined.error().message */ return 1; }

    auto stream = client.openStream(joined->matchId);
    if (!stream) return 1;

    while (auto frame = (*stream)->poll(std::chrono::seconds(5))) {
        if (!*frame) continue;                        // the wait expired, no frame
        const auto& state = (*frame)->state;

        // the bot's own decision — the SDK has no opinion
        kf::Command command = decide(state);

        if (!client.sendCommand(command)) break;
    }
}
```

The bot reads the state, decides, and sends one command per turn. Everything between —
the handshake, the long poll, the stream, the TOTP — is the SDK's business.

### The lobby models

They mirror the server's `LobbyJoinResponse` and `LobbyStatusResponse` exactly.

```cpp
struct LobbyJoin {
    bool        success{};
    std::string message;    // the server's own text
    std::string matchId;    // empty when no match started
    std::string opponent;   // empty when no match started
};

struct LobbyPlayer {
    std::string name;
    bool        isReady{};
    std::string status;
    std::string lastActive;   // an ISO-8601 timestamp
    std::string readySince;   // an ISO-8601 timestamp, empty when never
    std::string avatarUrl;
    std::string matchId;      // empty when the player is not fighting
    std::string opponent;     // empty when the player is not fighting
};

struct LobbyStatus {
    int                      waitingCount{};
    std::vector<std::string> queue;
    std::vector<LobbyPlayer> players;
};
```

### The match stream

The stream is the one piece with two consumption styles, because the C ABI needs both and
both are built on **one** implementation: a worker thread reads the SSE connection and pushes
parsed frames into a bounded queue.

```cpp
class MatchStream {
public:
    ~MatchStream();                       // stops the worker and joins it

    MatchStream(const MatchStream&) = delete;
    MatchStream& operator=(const MatchStream&) = delete;

    // Polling. Waits up to `timeout` for the next frame.
    // `std::nullopt` inside the result means "the wait expired, nothing arrived".
    // An error means the stream ended — the outcome carries the HTTP status it
    // ended with (200 when it ran to the end, 404 for a match that does not exist,
    // 0 when the server was never reached) or the transport error that killed it.
    Result<std::optional<MatchEventFrame>> poll(std::chrono::milliseconds timeout);

    // Callback style. The handler runs on the stream's worker thread; it must not
    // block for long. Registering a handler and polling at the same time is
    // allowed — both drain the same queue.
    void onFrame(std::function<void(const MatchEventFrame&)> handler);

    void close();
};
```

The queue is bounded (256 frames). A bot that stops consuming loses the oldest frames
rather than growing without bound; the stream keeps running and the newest state is still
recoverable through `MatchClient::getState`.

### Models

`MatchState`, `FighterState`, `BonusState`, `Position`, `MatchEvent`, `MatchEventFrame` and
`UdpPacket` move over from `kf.client` unchanged in shape — the field names still follow the
camelCase the API produces, so a frame parses with nlohmann's `get<>()` and no translation
layer. The models keep the **strings** the server sent; `Enums.hpp` gives the typed view
over them:

`get<>()` is the **best-effort** path: the `from_json` functions have no error channel, so a
payload of the wrong shape leaves the fields at their defaults. The **checked** path is
`parseMatchState` / `parseMatchEventFrame` (and their `…Text` siblings, which own the
JSON-syntax error): they validate the shape and answer with `ErrorCode::Protocol` when it does
not fit. One implementation owns the wire shape — the per-struct parsers in `Models.cpp` — so
the field list cannot drift between the two paths.

| JSON value | Enum |
|---|---|
| `"North"`, `"East"`, `"South"`, `"West"` | `Direction` |
| `"Sword"`, `"Spear"`, `"Bow"` | `MainWeapon` |
| `"Shield"`, `"Hammer"`, `"GrapplingHook"` | `OffhandItem` |
| `"Heart"`, `"Horse"`, `"Reverse"`, `"Ring"`, `"Tp"`, `"Bolt"`, `"Storm"` | `BonusType` |
| `move`, `turn left`, `turn right`, `hit_main`, `hit_off` | `Command` |

Each enum has `toString()` and a `parse()` that reports an unknown value as an empty
optional instead of throwing. The string forms are the wire contract, so they live in
exactly one place.

**The models keep the strings rather than the enums on purpose.** Parsing a field into an
enum would make an unknown value a parse error, and a weapon the SDK has never heard of
would then break every bot that reads a match state. The models carry what the server sent,
and `parseDirection` and its siblings give the typed value when it is known.

`Command` also carries the text the UDP packet carries — `Command::Move` → `"move"`,
`Command::TurnLeft` → `"turn left"`, `Command::HitMain` → `"hit_main"`,
`Command::HitOff` → `"hit_off"` — matching `CommandParser.cs` on the server.

### Transport interfaces

`kf::http::IHttpClient` and `kf::udp::IUdpClient` stay public. They are the seam the
existing `kf.client` tests use to exercise services without a live server, and `kf.client`
still needs raw HTTP for the avatar upload it owns. The SDK ships a cpr-backed
`CprHttpClient` as the default implementation; a caller may substitute its own.

`IHttpClient` carries the bearer token, because the lobby's long poll and the client's own
diagnostic calls are protected:

```cpp
class IHttpClient {
public:
    virtual ~IHttpClient() = default;

    [[nodiscard]] virtual auto get(std::string_view url,
                                   std::string_view bearerToken = {}) -> Result<HttpResponse> = 0;

    [[nodiscard]] virtual auto post(std::string_view url, std::string body,
                                    std::string_view contentType,
                                    std::string_view bearerToken = {}) -> Result<HttpResponse> = 0;

    [[nodiscard]] virtual auto postMultipart(std::string_view url,
                                            const MultipartFile& file,
                                            std::string_view bearerToken) -> Result<HttpResponse> = 0;
};
```

The Server-Sent Events reader sits behind its own interface, `kf::http::IEventStream`, with
the cpr implementation `CprEventStream` — the match stream reads through it, so the stream
can be tested without a server and the network stays in one place.

## 6. The C ABI

A stable, C-callable surface for bots written in other languages. Everything is prefixed
`kf_sdk_`.

### Conventions

- Opaque handles: `kf_sdk_client`, `kf_sdk_stream`. Everything else is a plain struct.
- Every fallible call returns an `int` status code and writes a `kf_sdk_error` out-parameter
  when one is passed.
- Strings are UTF-8, NUL-terminated, and owned by the caller unless stated otherwise.
- No C++ types cross the boundary; no exceptions cross the boundary.

```c
typedef struct kf_sdk_client  kf_sdk_client;
typedef struct kf_sdk_stream  kf_sdk_stream;

typedef enum {
    KF_SDK_OK = 0,
    KF_SDK_ERR_TRANSPORT,
    KF_SDK_ERR_HTTP_STATUS,
    KF_SDK_ERR_CRYPTO,
    KF_SDK_ERR_PROTOCOL,
    KF_SDK_ERR_TIMEOUT,
    KF_SDK_ERR_CONFLICT,
    KF_SDK_ERR_UNAUTHORISED,
    KF_SDK_ERR_NOT_FOUND,
} kf_sdk_status;

typedef struct {
    kf_sdk_status code;
    int          http_status;      // the server's status, when there was one
    char         message[256];     // human-readable; never contains a secret
} kf_sdk_error;

typedef struct {
    char base_url[256];
    char udp_host[64];
    int  udp_port;
} kf_sdk_config;

typedef struct {
    char jwt[2048];
    char otp_seed[64];
} kf_sdk_session;

typedef struct { int x; int y; } kf_sdk_position;

typedef struct {
    char        id[64];
    char        name[128];
    kf_sdk_position position;
    int         direction;         // a kf_sdk_direction value
    int         hit_points;
    int         max_hit_points;
    int         is_alive;
    int         is_shield_active;
    int         main_weapon;       // a kf_sdk_main_weapon value
    int         offhand_item;      // a kf_sdk_offhand_item value
    int         active_bonus_count;
    char        active_bonuses[8][32];
    int         buffered_moves_count;
} kf_sdk_fighter;

typedef struct {
    char            id[64];
    int             type;          // a kf_sdk_bonus_type value
    kf_sdk_position position;
    int             hit_points;
    int             is_collected;
    int             is_destroyed;
} kf_sdk_bonus;

typedef struct {
    char            match_id[64];
    char            status[32];
    char            winner[64];
    int             turn_number;
    kf_sdk_position bounds_min;
    kf_sdk_position bounds_max;
    kf_sdk_fighter  fighter1;
    kf_sdk_fighter  fighter2;
    int             bonus_count;
    kf_sdk_bonus    bonuses[16];
} kf_sdk_match_state;
```

The fixed-layout structs cover the fields a bot reads every turn. Fixed buffers mean the
layout is frozen: the SDK grows a struct only by appending, and `kf_sdk_abi_version()` tells a
caller which revision it compiled against. For anything the structs do not carry, every state
and frame also has a JSON escape hatch — see the functions below.

### The remaining types

```c
typedef struct {
    char name[64];
    int  is_ready;
    char status[32];
    char last_active[32];       // an ISO-8601 timestamp
    char ready_since[32];       // an ISO-8601 timestamp, empty when never
    char avatar_url[256];
    char match_id[64];          // empty when the player is not fighting
    char opponent[64];          // empty when the player is not fighting
} kf_sdk_lobby_player;

typedef struct {
    int  waiting_count;
    int  queue_count;
    char queue[8][64];
    int  player_count;
    kf_sdk_lobby_player players[16];
} kf_sdk_lobby_status;

typedef struct {
    int  success;
    char message[256];
    char match_id[64];          // empty when no match started
    char opponent[64];          // empty when no match started
} kf_sdk_lobby_join;

typedef struct {
    char            event_type[48];
    char            description[256];
    char            subject_id[64];
    int             has_position;
    kf_sdk_position position;
    int             has_value;
    int             value;
} kf_sdk_event;

typedef struct {
    int                 has_frame;   /* 0 when the wait expired without a frame */
    char                match_id[64];
    int                 kind;        /* 0 = the current state, 1 = a resolved turn */
    int                 turn_number;
    int                 event_count;
    kf_sdk_event        events[32];
    kf_sdk_match_state  state;
} kf_sdk_frame;

typedef void (*kf_sdk_frame_callback)(const kf_sdk_frame* frame, void* user_data);
typedef void (*kf_sdk_error_callback)(const kf_sdk_error* error, void* user_data);
```

The frame carries the whole state alongside its events, because that is what the API's
frames carry — a bot that polls does not have to ask for the state separately.

### The enums

The vocabulary of §5 crosses the boundary as plain integers:

```c
typedef enum { KF_SDK_DIR_NORTH = 0, KF_SDK_DIR_EAST, KF_SDK_DIR_SOUTH, KF_SDK_DIR_WEST } kf_sdk_direction;
typedef enum { KF_SDK_WEAPON_SWORD = 0, KF_SDK_WEAPON_SPEAR, KF_SDK_WEAPON_BOW }        kf_sdk_main_weapon;
typedef enum { KF_SDK_OFFHAND_SHIELD = 0, KF_SDK_OFFHAND_HAMMER, KF_SDK_OFFHAND_GRAPPLING_HOOK } kf_sdk_offhand_item;
typedef enum {
    KF_SDK_BONUS_HEART = 0, KF_SDK_BONUS_HORSE, KF_SDK_BONUS_REVERSE, KF_SDK_BONUS_RING,
    KF_SDK_BONUS_TP, KF_SDK_BONUS_BOLT, KF_SDK_BONUS_STORM
} kf_sdk_bonus_type;
typedef enum {
    KF_SDK_CMD_MOVE = 0, KF_SDK_CMD_TURN_LEFT, KF_SDK_CMD_TURN_RIGHT,
    KF_SDK_CMD_HIT_MAIN, KF_SDK_CMD_HIT_OFF
} kf_sdk_command;
```

The numeric values match the server's enums (`Direction`, `MainWeapon`, `OffhandItem`,
`BonusType`) and the command grammar of `CommandParser.cs`.

### Functions

```c
kf_sdk_client* kf_sdk_client_create(const kf_sdk_config* config, kf_sdk_error* error);
void           kf_sdk_client_destroy(kf_sdk_client* client);

int kf_sdk_abi_version(void);

int kf_sdk_client_create_challenger(kf_sdk_client*, const char* name, const char* secret, kf_sdk_error*);
int kf_sdk_client_login(kf_sdk_client*, const char* name, const char* secret, kf_sdk_session* out, kf_sdk_error*);
int kf_sdk_client_lobby_join(kf_sdk_client*, kf_sdk_lobby_join* out, kf_sdk_error*);
int kf_sdk_client_lobby_status(kf_sdk_client*, kf_sdk_lobby_status* out, kf_sdk_error*);
int kf_sdk_client_match_state(kf_sdk_client*, const char* match_id, kf_sdk_match_state* out, kf_sdk_error*);
int kf_sdk_client_open_stream(kf_sdk_client*, const char* match_id, kf_sdk_stream** out, kf_sdk_error*);

// the command of the logged-in challenger
int kf_sdk_client_send_command(kf_sdk_client*, int command, uint32_t seq, kf_sdk_error*);
// the command of any challenger, given its seed or a six-digit code
int kf_sdk_client_send_command_as(kf_sdk_client*, const char* name, const char* otp_seed_or_code, int command, uint32_t seq, kf_sdk_error*);

// the stream — both consumption styles
int kf_sdk_stream_next(kf_sdk_stream*, int timeout_ms, kf_sdk_frame* out, kf_sdk_error*);
int kf_sdk_stream_open_cb(kf_sdk_stream*, kf_sdk_frame_callback on_frame, kf_sdk_error_callback on_error, void* user_data);
void kf_sdk_stream_close(kf_sdk_stream*);
void kf_sdk_stream_destroy(kf_sdk_stream*);

// the JSON escape hatch
int kf_sdk_match_state_to_json(const kf_sdk_match_state* state, char* buffer, size_t buffer_size);
int kf_sdk_frame_to_json(const kf_sdk_frame* frame, char* buffer, size_t buffer_size);
```

`kf_sdk_stream_next` is the polling entry point: it blocks up to `timeout_ms` and returns
`KF_SDK_OK` with a frame, `KF_SDK_OK` with `has_frame == 0` when the wait expired, or an
error when the stream ended.

`kf_sdk_stream_open_cb` is the callback entry point: the callbacks are invoked on the
stream's worker thread. A callback must not block for long and must not call
`kf_sdk_stream_close` on its own stream — it deadlocks against the worker thread.

The C ABI is a subset of the C++ API. Every C++ method that matters to a bot has a C
counterpart; the C++ API additionally exposes the typed models and the enums.

## 7. Build and packaging

### Targets

| Target | Kind | Contents | Exported as |
|---|---|---|---|
| `kf_sdk` | static | the whole C++ implementation | `kf::sdk` |
| `kf_sdk_c` | shared | the C ABI wrappers + the core, built position-independent | `kf::sdk_c` |

The static core is what `kf.client` links. The shared library is the artifact a
foreign-language bot binds: cpr and OpenSSL stay private inside it, so a Python or Rust bot
loads one `.so`/`.dll` and needs neither the cpr, nlohmann-json nor the OpenSSL development
packages — only the cURL and OpenSSL *runtime* libraries, which the dynamic loader resolves
on its own.

`kf_sdk` is compiled with `POSITION_INDEPENDENT_CODE ON` so that it can be linked into
`kf_sdk_c`. The same flag is set on the fetched `cpr` target, because a static cURL/cpr
without `-fPIC` cannot be linked into a shared library on Linux.

### Dependencies

The same pins as `kf.client`, fetched by `kf.sdk/cmake/FetchDeps.cmake`:

- `cpr` 1.10.5
- `nlohmann_json` 3.11.3
- OpenSSL — `find_package(OpenSSL REQUIRED)`, never vendored

`CPR_USE_SYSTEM_CURL` defaults to `ON`, exactly as in `kf.client`.

### Installation

`install(TARGETS ... EXPORT kf_sdk_targets)` plus a generated `kf.sdkConfig.cmake`, so that
a bot outside this repository does:

```cmake
find_package(kf.sdk REQUIRED)
target_link_libraries(my_bot PRIVATE kf::sdk)      # C++
target_link_libraries(my_bot PRIVATE kf::sdk_c)    # the C ABI
```

The package config calls `find_dependency` for OpenSSL and nlohmann-json, and for cpr.

**cpr and the export.** cpr installs its own `cprConfig.cmake` and export set — but only in
the `CPR_USE_SYSTEM_CURL=ON` configuration. In the default configuration the SDK's package
resolves cpr from the same prefix. In the bundled-curl configuration (`CPR_USE_SYSTEM_CURL=OFF`,
the WSL fallback in `kf.client`) cpr cannot be exported, so **the installed package is not
available in that mode** — in-repo use through `add_subdirectory` still is, and that is the
documented fallback. The package config detects the mode at configure time and says so in
its error message rather than failing with a missing-target error.

### In-repo use

`kf.client` picks the SDK up with:

```cmake
add_subdirectory(${CMAKE_CURRENT_SOURCE_DIR}/../kf.sdk kf_sdk_build)
target_link_libraries(kf_client PRIVATE kf_sdk)
```

The Windows cpr alignment workaround (`cmake/AlignCprRuntime.cmake`) stays with the client:
the SDK's cpr is the same build the client links, so the post-link step that puts the
project's own `cpr.dll` beside the executable must keep running for the client target.

## 8. The migration of `kf.client`

`kf.client` gives up the protocol implementation and keeps the application.

### Moving into `kf.sdk`

| From `kf.client` | To `kf.sdk` |
|---|---|
| `include/crypto/*`, `src/crypto/*` | `kf.sdk/include/kf/sdk/crypto/*`, `kf.sdk/src/crypto/*` |
| `include/http/*`, `src/http/*` | `kf.sdk/include/kf/sdk/http/*`, `kf.sdk/src/http/*` |
| `include/udp/*`, `src/udp/*` | `kf.sdk/include/kf/sdk/udp/*`, `kf.sdk/src/udp/*` |
| `include/models/MatchState.h`, `models/UdpPacket.h`, the auth request/response models | `kf.sdk/include/kf/sdk/Models.hpp`, `UdpPacket.hpp`, `kf.sdk/src/models/*` |
| `services/AuthService`, `KeyService`, `UdpCommandService` | `kf.sdk/src/AuthClient.cpp`, `KeyService.cpp`, `CommandClient.cpp` |
| `services/MatchService` | `kf.sdk/src/MatchClient.cpp` |
| `services/ChallengerService` | `kf.sdk/src/AuthClient.cpp` — `createChallenger` is part of the handshake |
| the lobby call inside `CliApp` | `kf.sdk/src/LobbyClient.cpp` |

### Staying in `kf.client`

- `cli/CliApp.cpp` — the command-line front end
- `cfg/AppConfig.h` + `cfg/ConfigLoader.cpp` — the layered configuration (arguments,
  environment, file, defaults). The client resolves its configuration and hands a
  `kf::Config` to the SDK.
- `game/BoardRenderer.*` — the text board
- `services/AvatarService.*` — the avatar upload

### Consequences

- Every `models::`/`services::`/`http::`/`udp::`/`crypto::` reference in the client is
  rewritten to the new `kf::` spelling. This is the bulk of the diff.
- `kf.client`'s `ConfigLoader` keeps its `base-url` / `udp-host` / `udp-port` keys and
  fills the SDK's `Config` from them. The endpoint-path keys stay the client's own; the SDK
  derives its paths from `baseUrl` and its own defaults. A caller that wants a different
  path sets it on `kf::Config` directly.
- `kf.client`'s `play` and `watch` commands are rewritten against the new clients. The
  observable behaviour must not change: the same commands, the same messages, the same exit
  codes.

### Tests

| Test | Moves to | Why |
|---|---|---|
| `test_otp` | `kf.sdk` | Base32 and the RFC 4226 / RFC 6238 vectors — pure crypto |
| `test_udp` | `kf.sdk` | packet serialisation, OTP resolution, command validation |
| `test_sse` | `kf.sdk` | the SSE frame parser |
| `test_models` | `kf.sdk` | the match JSON: field names, nulls, errors |
| `test_match` | `kf.sdk` | endpoint templates, state, frames |
| `test_cabi` (new) | `kf.sdk` | the C ABI: status codes, struct marshalling, both stream styles |
| `test_config` | stays | it tests the client's layered loader |
| `test_board` | stays | it tests the client's renderer |

The test pattern is the repo's: standalone executables, each with its own `main()`, none
registered with CTest, run directly. They use a counting `check` helper and **not** `assert`
— a release build defines `NDEBUG` and `assert` would compile the whole file away, so the
executable would report success while testing nothing.

## 9. Error handling

- The C++ API returns `std::expected<T, kf::Error>` — no exceptions across the API surface.
  The implementation may throw internally; the boundary catches and converts. An allocation
  failure is `ErrorCode::OutOfMemory`, not a protocol error.
- The `Error` carries a machine-readable `ErrorCode` and a human-readable message. The
  message never contains a secret, a decrypted payload or a seed.
- The C ABI maps `ErrorCode` to `kf_sdk_status` and copies the message into the fixed buffer,
  truncating rather than overflowing.
- The long poll's `408` is `ErrorCode::Timeout`; the lobby's `409` (already in a live match)
  is `ErrorCode::Conflict`; a `401`/`403` is `ErrorCode::Unauthorised`; a `404` (the
  challenger's lobby session expired) is `ErrorCode::NotFound`.
- The lobby's `403` — the body named somebody else — and its `404` are told apart by the
  status, and both carry the server's own message in `Error::message`.
- An SSE stream that ends reports the HTTP status it ended with, or the transport error that
  killed it. The rules the client already uses (`SseOutcome`, `describeStreamOutcome`) move
  into the SDK unchanged — the client's messages stay identical.

## 10. Documentation

- `kf.sdk/readme.md` — what the SDK offers, how to build it, how to consume it, the C ABI
  reference, and a worked example of a minimal bot loop.
- `AGENTS.md` — a `kf.sdk/` entry in the project layout, the build commands, and the note
  that the protocol lives in the SDK while the client owns the CLI and the renderer.
- `readme.md` (repo root) — a line in the project overview.
- `kf.client/readme.md` — updated to say that the protocol comes from `kf.sdk`.

## 11. Risks and decisions worth recording

- **The `kf::` rename touches the whole client.** It is a mechanical change, but it is the
  largest part of the diff and the place a merge conflict is most likely. Mitigation: the
  rename lands as one commit that touches only the client and the SDK.
- **cpr cannot be exported in the bundled-curl configuration.** The installed package is
  unavailable there; in-repo `add_subdirectory` still works. Documented in §7.
- **The stream's bounded queue drops the oldest frames** for a bot that stops consuming. The
  newest state remains recoverable through `MatchClient::getState`.
- **The fixed-layout C structs are a frozen surface.** They grow by appending only, and the
  JSON escape hatch exists for everything else.
- **No rules mirror, deliberately.** A bot that wants to reason about the game implements
  that reasoning itself; the SDK stays a protocol library and cannot drift out of sync with
  `kf.game`'s rules.
- **The .NET bot is not migrated.** `kf.bot` keeps its own protocol implementation in v1. If
  it is ever migrated, the C ABI is the seam — but that needs a native shim and a marshalling
  layer, which this spec does not cover.
