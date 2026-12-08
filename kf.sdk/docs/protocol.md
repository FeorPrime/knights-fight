# The protocol: the vocabulary and the models

See the [game rules](../../docs/rules.md) for the behavior behind these models.

Two headers carry the shape of the wire format: `kf/sdk/Enums.hpp` for the names, and
`kf/sdk/Models.hpp` for the payloads.

## The vocabulary

```cpp
#include "kf/sdk/Enums.hpp"

enum class Direction { North, East, South, West };
enum class MainWeapon { Sword, Spear, Bow };
enum class OffhandItem { Shield, Hammer, GrapplingHook };
enum class BonusType { Heart, Horse, Reverse, Ring, Tp, Bolt, Storm };
enum class Command { Move, TurnLeft, TurnRight, HitMain, HitOff };
```

These names are **the contract with the server**. They are written down in exactly one
place — here — so there is no second copy to drift.

### The names the server sends

`toString` gives the text that travels on the wire:

| Enum | `toString` |
|---|---|
| `Direction::North` | `"North"` |
| `MainWeapon::Sword` | `"Sword"` |
| `OffhandItem::GrapplingHook` | `"GrapplingHook"` |
| `BonusType::Tp` | `"Tp"` |
| `Command::Move` | `"move"` |
| `Command::TurnLeft` | `"turn left"` |
| `Command::TurnRight` | `"turn right"` |
| `Command::HitMain` | `"hit_main"` |
| `Command::HitOff` | `"hit_off"` |

The commands are lower case and spelled the way the server's grammar accepts them —
`^move$`, `^hit_(main|off)$` and `^turn\s+(left|right)$` in
`kf.api/Infrastructure/Models/Commands/CommandParser.cs`.

`toString` returns an **empty string** for a value that is not in the enum. That matters
when the value comes from outside — a C ABI number, for example — where an unchecked cast
would otherwise send `"move"` on the wire for a command nobody chose.

### Parsing

```cpp
[[nodiscard]] auto parseDirection(std::string_view text) noexcept -> std::optional<Direction>;
[[nodiscard]] auto parseMainWeapon(std::string_view text) noexcept -> std::optional<MainWeapon>;
[[nodiscard]] auto parseOffhandItem(std::string_view text) noexcept -> std::optional<OffhandItem>;
[[nodiscard]] auto parseBonusType(std::string_view text) noexcept -> std::optional<BonusType>;
[[nodiscard]] auto parseCommand(std::string_view text) noexcept -> std::optional<Command>;
```

The parsers never throw and never allocate. An unknown value is an **empty optional**, so a
value the SDK does not know cannot break a bot:

```cpp
if (const auto weapon = kf::parseMainWeapon(fighter.mainWeapon)) {
    switch (*weapon) {
        case kf::MainWeapon::Sword: /* ... */ break;
        // ...
    }
}
// an unknown weapon leaves the optional empty - and the string is still there
```

The case does not matter. The whitespace handling **does differ** between the two groups,
and that is deliberate:

| | `"North"` | `"North "` | `" move "` | `"turn  left"` | `"hit main"` |
|---|---|---|---|---|---|
| the value parsers | ✅ | ❌ | ❌ | ❌ | ❌ |
| `parseCommand` | ❌ | ❌ | ✅ | ✅ | ❌ |

The value names are the server's own enum names, compared exactly (ignoring case). The
command parser is lenient about whitespace — a run of spaces matches the single space of the
word — because the text arrives over UDP and a stray space should not lose a move. The
underscore of `hit_main` is part of the word: **`"hit main"` and `"hitmain"` are not
commands**, and the parser rejects both.

### The models keep the strings

The models do **not** store enums. They store the strings the server sent, and the enums
are a typed view over them. That way a new weapon on the server does not break every bot —
the string is there, and `parseMainWeapon` simply answers "I do not know this one".

## The models

```cpp
#include "kf/sdk/Models.hpp"

struct Position { int x; int y; };

struct FighterState {
    std::string id;
    std::string name;
    Position position;
    std::string direction;
    int hitPoints;
    int maxHitPoints;
    bool isAlive;
    bool isShieldActive;
    std::string mainWeapon;
    std::string offhandItem;
    std::vector<std::string> activeBonuses;
    int bufferedMovesCount;
};

struct BonusState {
    std::string id;
    std::string type;
    Position position;
    int hitPoints;
    bool isCollected;
    bool isDestroyed;
};

struct MatchState {
    std::string matchId;
    std::string status;
    std::string winner;
    int turnNumber;
    Position boundsMin;
    Position boundsMax;
    FighterState fighter1;
    FighterState fighter2;
    std::vector<BonusState> bonuses;
};

struct MatchEvent {
    std::string eventType;
    std::string description;
    std::string subjectId;
    bool hasPosition;
    Position position;
    bool hasValue;
    int value;
};

struct MatchEventFrame {
    std::string matchId;
    std::string kind;         // "state" or "turn"
    int turnNumber;
    std::vector<MatchEvent> events;
    MatchState state;
};
```

The field names follow the camelCase the API produces, so a payload needs no translation
layer.

`MatchEvent` is the one with optional fields: the API sends `null` for the fields an event
does not carry, so `subjectId` is empty, and `hasPosition` / `hasValue` say whether the
position and the value are there.

### The lobby and the session

```cpp
struct LobbyJoin {
    bool success;
    std::string message;     // the server's own message
    std::string matchId;     // empty when no match started
    std::string opponent;    // empty when no match started
};

struct LobbyPlayer {
    std::string name;
    bool isReady;
    std::string status;
    std::string lastActive;   // ISO-8601
    std::string readySince;   // ISO-8601, empty when never
    std::string avatarUrl;
    std::string matchId;      // empty when the player is not fighting
    std::string opponent;     // empty when the player is not fighting
};

struct LobbyStatus {
    int waitingCount;
    std::vector<std::string> queue;
    std::vector<LobbyPlayer> players;
};

struct AuthSession {
    std::string name;
    std::string jwt;
    std::string otpSeed;
    std::string udpHost;
};
```

These are plain data — **there is no parser for them yet**. The lobby's payloads are
not read by the SDK at the moment; see [status.md](status.md).

## Reading a payload

There are two ways in, and the difference matters.

### The checked way — `parseMatchState` and friends

```cpp
[[nodiscard]] auto parseMatchState(const nlohmann::json& json) -> Result<MatchState>;
[[nodiscard]] auto parseMatchEventFrame(const nlohmann::json& json) -> Result<MatchEventFrame>;
[[nodiscard]] auto parseMatchStateText(std::string_view text) -> Result<MatchState>;
[[nodiscard]] auto parseMatchEventFrameText(std::string_view text) -> Result<MatchEventFrame>;
```

They check the shape of the payload and answer with a protocol error when it does not fit.
They never throw.

```cpp
const auto state = kf::parseMatchStateText(response->body);
if (!state) {
    // the message names the field that did not fit
    std::cerr << state.error().message << "\n";
    return;
}
std::cout << state->fighter1.name << "\n";
```

The `Text` variants take the body as it comes off the wire and own the JSON-syntax error as
well: a body that is not JSON at all is a protocol error, exactly like a body of the wrong
shape.

### The best-effort way — nlohmann's `get<T>()`

```cpp
const auto json = nlohmann::json::parse(body);
const auto frame = json.get<kf::MatchEventFrame>();
```

This works and never throws, but it has **no error channel**: when the payload does not
fit, the target keeps its defaults and the caller cannot tell a wrong state from an empty
one. Use it where the payload is known to be good; use the parsers where it matters.

The two paths share one implementation — the per-struct parsers in `kf.sdk/src/Models.cpp` —
so the list of required fields cannot drift between them.

### What is required

The checked path fails when a required field is missing or of the wrong type:

| Struct | Required |
|---|---|
| `Position` | `x`, `y` — integers |
| `FighterState` | `id`, `name`, `direction`, `mainWeapon`, `offhandItem` — strings; `position` — object; `hitPoints`, `maxHitPoints`, `bufferedMovesCount` — integers; `isAlive`, `isShieldActive` — booleans; `activeBonuses` — array of strings |
| `BonusState` | `id`, `type` — strings; `position` — object; `hitPoints` — integer; `isCollected`, `isDestroyed` — booleans |
| `MatchState` | `matchId`, `status`, `winner` — strings; `turnNumber` — integer; `boundsMin`, `boundsMax`, `fighter1`, `fighter2` — objects; `bonuses` — array |
| `MatchEvent` | `eventType`, `description` — strings; `subjectId`, `position`, `value` — optional (string / object / integer, or `null`) |
| `MatchEventFrame` | `matchId`, `kind` — strings; `turnNumber` — integer; `events` — array; `state` — object |

`winner` is the server's own enum name — `"None"` before a match is decided, never `null`.
`kind` is `"state"` for the first frame of a stream and `"turn"` for a resolved turn; the
first frame carries an empty `events` array and a full `state`.

A bot in another language reads the same models through the **C ABI**, where they are the
plain structs `kf_sdk_match_state` and `kf_sdk_frame`. See [c-abi.md](c-abi.md).
