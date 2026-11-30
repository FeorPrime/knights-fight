# kf.sdk Library Implementation Plan

> **Status (2026-12-01): executed.** Tasks 1–14 are done — the library, the crypto, the HTTP and UDP transports, the auth/lobby/match/command clients, the `MatchStream`, the `kf::Client` facade, the C ABI and the install rules with the exported package (`kf::sdk`, `kf::sdk_c`, proven by `kf.sdk/tests/consumer/`). Deviations: `KF_SDK_INSTALL` defaults to `PROJECT_IS_TOP_LEVEL` so the embedded client build installs nothing, and `JSON_Install` is forced on so nlohmann_json's config lands in the prefix. The C ABI delegates session and client calls to the facade.

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Build `kf.sdk/` — a standalone C++23 library that owns the KnightFight client protocol (encrypted auth, lobby long-poll, match state + SSE stream, UDP game commands) and exposes it through a C++ API and a stable C ABI.

**Architecture:** One static library `kf_sdk` holds the whole C++ implementation; one shared library `kf_sdk_c` holds the C ABI and links the static core, so a foreign-language bot binds one `.so`/`.dll` with cpr and OpenSSL private inside it. The C++ API is a `kf::Client` facade over four composable clients (`AuthClient`, `LobbyClient`, `MatchClient`, `CommandClient`), all returning `std::expected<T, kf::Error>`. The transport sits behind `http::IHttpClient`, `http::IEventStream` and `udp::IUdpClient` so every client is testable without a live server.

**Tech Stack:** C++23, CMake ≥ 3.28, cpr 1.10.5, nlohmann_json 3.11.3, OpenSSL (system).

**Spec:** `docs/superpowers/specs/2026-11-27-kf-sdk-design.md`

---

## Global Constraints

- C++23: `set(CMAKE_CXX_STANDARD 23)`, `CMAKE_CXX_STANDARD_REQUIRED ON`, `CMAKE_CXX_EXTENSIONS OFF`.
- Every public header uses `#ifndef KF_SDK_…_HPP` include guards.
- Every namespace is `kf`, `kf::http`, `kf::udp` or `kf::crypto`. The C ABI uses the `kf_sdk_` prefix for every symbol.
- The public API returns `std::expected<T, kf::Error>`. No exception crosses a public boundary.
- `Error::message` never contains a secret, a decrypted payload, an OTP seed or a JWT. The SDK **never writes to stdout or stderr** — the moved auth code's debug prints are dropped.
- Tests are standalone executables with their own `main()`, none registered with CTest, run directly. They use a counting `check` helper and **never `assert`** — a release build defines `NDEBUG` and `assert` would compile the assertions away, so the executable would report success while testing nothing.
- Dependencies are fetched by `kf.sdk/cmake/FetchDeps.cmake` with the same pins as `kf.client`: cpr `1.10.5`, nlohmann_json `v3.11.3`. `CPR_USE_SYSTEM_CURL` defaults to `ON`.
- **cpr is built static inside the SDK.** cpr declares `option(BUILD_SHARED_LIBS ... ON)`, so without this the fetched cpr is a shared library and the SDK's artifacts carry it as a runtime dependency instead of holding it inside. The value is restored right after the fetch, so a parent project keeps deciding the linkage of its own targets.
- **No public header under `kf.sdk/include/` may include `cpr/cpr.h`.** nlohmann-json is a PUBLIC dependency because the public headers include `nlohmann/json.hpp`; cpr is PRIVATE because nothing public may leak it.
- `CMAKE_POSITION_INDEPENDENT_CODE ON` before `FetchContent_MakeAvailable`, so the static cpr can be linked into the shared `kf_sdk_c`.
- Compiler flags: MSVC `/W4 /utf-8`, otherwise `-Wall -Wextra -Wpedantic`.
- Build directory: `kf.sdk/build/` (already covered by the repo's `.gitignore` `build/` rule).

---

## File Structure

```
kf.sdk/
├── CMakeLists.txt
├── cmake/
│   ├── FetchDeps.cmake
│   └── kf.sdkConfig.cmake.in
├── include/kf/sdk/
│   ├── Config.hpp            # the resolved endpoint URLs and the UDP target
│   ├── Error.hpp             # ErrorCode, Error, Result
│   ├── Enums.hpp             # Direction, MainWeapon, OffhandItem, BonusType, Command
│   ├── Models.hpp            # the match state, the lobby models, AuthSession
│   ├── UdpPacket.hpp         # the game-command packet
│   ├── Client.hpp            # the facade
│   ├── AuthClient.hpp
│   ├── LobbyClient.hpp
│   ├── MatchClient.hpp
│   ├── MatchStream.hpp
│   ├── CommandClient.hpp
│   ├── crypto/
│   │   ├── Base32.hpp  Base64.hpp  OtpService.hpp
│   │   ├── ClientKeyManager.hpp  IRsaEncryptor.hpp
│   │   └── OpensslRsaEncryptor.hpp  AesGcmDecryptor.hpp
│   ├── http/
│   │   ├── IHttpClient.hpp  CprHttpClient.hpp
│   │   ├── IEventStream.hpp  CprEventStream.hpp
│   │   └── SseFrameParser.hpp  SseOutcome.hpp
│   └── udp/
│       ├── IUdpClient.hpp  UdpClient.hpp
├── include/kf/sdk/c/
│   ├── kf_sdk_types.h
│   └── kf_sdk.h
├── src/
│   ├── Config.cpp  Enums.cpp  AuthClient.cpp  LobbyClient.cpp
│   ├── MatchClient.cpp  MatchStream.cpp  CommandClient.cpp  Client.cpp
│   ├── crypto/  http/  udp/
│   └── cabi/kf_sdk.cpp
├── tests/
│   ├── support/FakeHttpClient.hpp  FakeEventStream.hpp  FakeUdpClient.hpp
│   ├── test_sdk.cpp  test_enums.cpp  test_models.cpp  test_otp.cpp
│   ├── test_sse.cpp  test_udp.cpp  test_auth.cpp  test_lobby.cpp
│   ├── test_match.cpp  test_stream.cpp  test_command.cpp
│   ├── test_client.cpp  test_cabi.cpp
└── readme.md
```

---

### Task 1: The project skeleton, `Error` and `Config`

**Files:**
- Create: `kf.sdk/CMakeLists.txt`
- Create: `kf.sdk/cmake/FetchDeps.cmake`
- Create: `kf.sdk/include/kf/sdk/Error.hpp`
- Create: `kf.sdk/include/kf/sdk/Config.hpp`
- Create: `kf.sdk/src/Config.cpp`
- Create: `kf.sdk/tests/test_sdk.cpp`

**Interfaces:**
- Consumes: nothing.
- Produces: `kf::ErrorCode`, `kf::Error`, `kf::Result<T>`, `kf::makeError(ErrorCode, std::string, int)`, `kf::errorCodeForStatus(int)`, `kf::Config` with resolved absolute URLs and `kf::Config::matchStateUrlFor(matchId)` / `matchStreamUrlFor(matchId)`.

- [ ] **Step 1: Write the failing test**

Create `kf.sdk/tests/test_sdk.cpp`:

```cpp
// The foundations of the SDK: the error vocabulary and the configuration
// that resolves the endpoints.
//
// The checks do not use assert: a release build defines NDEBUG, and assert
// would compile the whole file away.

#include "kf/sdk/Config.hpp"
#include "kf/sdk/Error.hpp"

#include <iostream>
#include <string>

namespace {

    int failures = 0;

    void check(bool condition, const std::string& what) {
        if (!condition) {
            std::cerr << "[FAIL] " << what << "\n";
            ++failures;
        } else {
            std::cout << "[ok] " << what << "\n";
        }
    }

} // namespace

void test_error_codes() {
    check(kf::errorCodeForStatus(401) == kf::ErrorCode::Unauthorised, "401 is Unauthorised");
    check(kf::errorCodeForStatus(403) == kf::ErrorCode::Unauthorised, "403 is Unauthorised");
    check(kf::errorCodeForStatus(404) == kf::ErrorCode::NotFound, "404 is NotFound");
    check(kf::errorCodeForStatus(408) == kf::ErrorCode::Timeout, "408 is Timeout");
    check(kf::errorCodeForStatus(409) == kf::ErrorCode::Conflict, "409 is Conflict");
    check(kf::errorCodeForStatus(500) == kf::ErrorCode::HttpStatus, "500 is HttpStatus");

    const auto error = kf::makeError(kf::ErrorCode::Timeout, "no opponent", 408);
    check(error.code == kf::ErrorCode::Timeout, "the code survives");
    check(error.httpStatus == 408, "the status survives");
    check(error.message == "no opponent", "the message survives");
}

void test_config_defaults() {
    const kf::Config config;

    check(config.baseUrl == "http://localhost:5000/api", "the development base URL");
    check(config.publicKeyUrl == "http://localhost:5000/api/auth/public-key", "the public key URL");
    check(config.loginUrl == "http://localhost:5000/api/auth/login", "the login URL");
    check(config.challengerUrl == "http://localhost:5000/api/challenger", "the challenger URL");
    check(config.lobbyUrl == "http://localhost:5000/api/lobby", "the lobby URL");
    check(config.lobbyStatusUrl == "http://localhost:5000/api/lobby/status", "the lobby status URL");
    check(config.udpHost == "127.0.0.1", "the UDP host");
    check(config.udpPort == 5050, "the UDP port");
}

void test_config_match_urls() {
    auto config = kf::Config("http://example.test/api");

    check(config.publicKeyUrl == "http://example.test/api/auth/public-key",
          "another base URL derives the endpoints");
    check(config.matchStateUrlFor("abc") == "http://example.test/api/match/abc/state",
          "the match state URL carries the id");
    check(config.matchStreamUrlFor("abc") == "http://example.test/api/match/abc/stream",
          "the match stream URL carries the id");
}

int main() {
    test_error_codes();
    test_config_defaults();
    test_config_match_urls();

    if (failures > 0) {
        std::cerr << failures << " check(s) failed.\n";
        return 1;
    }
    std::cout << "All checks passed.\n";
    return 0;
}
```

- [ ] **Step 2: Run the test to verify it fails**

Run: `cmake -S kf.sdk -B kf.sdk/build -DCMAKE_BUILD_TYPE=Release`

Expected: FAIL — `kf.sdk` does not exist yet, CMake reports "The source directory does not exist".

- [ ] **Step 3: Write the error header**

Create `kf.sdk/include/kf/sdk/Error.hpp`:

```cpp
// The error vocabulary of the SDK. Every public call returns an
// std::expected, so a caller always knows whether it got a value or a
// reason - and the reason is machine-readable, not only a message.

#ifndef KF_SDK_ERROR_HPP
#define KF_SDK_ERROR_HPP

#include <expected>
#include <string>
#include <utility>

namespace kf {

    /// Why a call failed. The HTTP status is mapped onto these, so a caller
    /// can tell a timeout from a conflict without parsing the message.
    enum class ErrorCode {
        Ok = 0,
        Transport,        // the connection itself failed
        HttpStatus,       // the server answered with a status nobody expected
        Crypto,           // encryption, decryption or hashing failed
        Protocol,         // a payload did not match the expected shape
        Timeout,          // the server held the request past the wait
        Conflict,         // 409 - the challenger is already in a live match
        Unauthorised,     // 401 / 403
        NotFound,         // 404
        OutOfMemory,      // the SDK could not allocate what it needed
    };

    /// What went wrong. The message is human-readable and safe to log: it
    /// never carries a secret, a seed, a JWT or a decrypted payload.
    struct Error {
        ErrorCode code{ErrorCode::Ok};
        int httpStatus{0};
        std::string message;

        [[nodiscard]] friend bool operator==(const Error&, const Error&) = default;
    };

    template <class T>
    using Result = std::expected<T, Error>;

    /// Builds an error that carries a message and, when there was one, the
    /// HTTP status the server answered with.
    [[nodiscard]] inline auto makeError(ErrorCode code, std::string message, int httpStatus = 0)
        -> Error
    {
        return Error{.code = code, .httpStatus = httpStatus, .message = std::move(message)};
    }

    /// Maps an HTTP status onto the code that describes it.
    [[nodiscard]] constexpr auto errorCodeForStatus(int status) -> ErrorCode
    {
        switch (status) {
            case 401:
            case 403:
                return ErrorCode::Unauthorised;
            case 404:
                return ErrorCode::NotFound;
            case 408:
                return ErrorCode::Timeout;
            case 409:
                return ErrorCode::Conflict;
            default:
                return ErrorCode::HttpStatus;
        }
    }

} // namespace kf

#endif // KF_SDK_ERROR_HPP
```

- [ ] **Step 4: Write the configuration header and source**

Create `kf.sdk/include/kf/sdk/Config.hpp`:

```cpp
// The configuration of the SDK: where the API lives and where the game
// protocol listens.
//
// The URLs are absolute, not paths below a base: the endpoints are the
// API's own (ApiMap.cs on the server), and a caller that overrides one of
// them - the desktop client does - must be able to point it anywhere.

#ifndef KF_SDK_CONFIG_HPP
#define KF_SDK_CONFIG_HPP

#include <string>

namespace kf {

    struct Config {
        std::string baseUrl{"http://localhost:5000/api"};
        std::string udpHost{"127.0.0.1"};
        int udpPort{5050};

        std::string publicKeyUrl;
        std::string loginUrl;
        std::string challengerUrl;
        std::string lobbyUrl;
        std::string lobbyStatusUrl;
        std::string matchStateUrl;   // holds the literal "{id}"
        std::string matchStreamUrl;  // holds the literal "{id}"

        /// Derives every endpoint from the development base URL.
        Config();

        /// Derives every endpoint from another base URL.
        explicit Config(std::string baseUrl);

        /// The match state URL of one match.
        [[nodiscard]] auto matchStateUrlFor(const std::string& matchId) const -> std::string;

        /// The event stream URL of one match.
        [[nodiscard]] auto matchStreamUrlFor(const std::string& matchId) const -> std::string;

    private:
        void deriveEndpoints();
    };

} // namespace kf

#endif // KF_SDK_CONFIG_HPP
```

Create `kf.sdk/src/Config.cpp`:

```cpp
#include "kf/sdk/Config.hpp"

namespace kf {

    namespace {
        /// Replaces the literal "{id}" of an endpoint template. The placeholder
        /// is replaced by hand: std::format would read it as a named argument.
        auto withId(std::string url, const std::string& id) -> std::string
        {
            const auto placeholder = url.find("{id}");
            if (placeholder == std::string::npos) {
                return url;
            }
            url.replace(placeholder, 4, id);
            return url;
        }
    } // namespace

    Config::Config() {
        deriveEndpoints();
    }

    Config::Config(std::string baseUrl) : baseUrl(std::move(baseUrl)) {
        deriveEndpoints();
    }

    void Config::deriveEndpoints() {
        publicKeyUrl = baseUrl + "/auth/public-key";
        loginUrl = baseUrl + "/auth/login";
        challengerUrl = baseUrl + "/challenger";
        lobbyUrl = baseUrl + "/lobby";
        lobbyStatusUrl = baseUrl + "/lobby/status";
        matchStateUrl = baseUrl + "/match/{id}/state";
        matchStreamUrl = baseUrl + "/match/{id}/stream";
    }

    auto Config::matchStateUrlFor(const std::string& matchId) const -> std::string {
        return withId(matchStateUrl, matchId);
    }

    auto Config::matchStreamUrlFor(const std::string& matchId) const -> std::string {
        return withId(matchStreamUrl, matchId);
    }

} // namespace kf
```

- [ ] **Step 5: Write the CMake files**

Create `kf.sdk/cmake/FetchDeps.cmake` — a copy of `kf.client/cmake/FetchDeps.cmake`, with the same pins:

```cmake
include(FetchContent)

# Turn off quiet mode so you can see download progress
set(FETCHCONTENT_QUIET OFF)

FetchContent_Declare(
        cpr
        GIT_REPOSITORY https://github.com/libcpr/cpr.git
        GIT_TAG        1.10.5
        GIT_SHALLOW    TRUE
        GIT_PROGRESS   TRUE
)
# System libcurl is the default; a plain set() here would also shadow a
# -DCPR_USE_SYSTEM_CURL=OFF from the command line, so only fill it in when
# the caller did not choose.
if(NOT DEFINED CPR_USE_SYSTEM_CURL)
    set(CPR_USE_SYSTEM_CURL ON)
endif()

FetchContent_Declare(
        nlohmann_json
        GIT_REPOSITORY https://github.com/nlohmann/json.git
        GIT_TAG        v3.11.3
        GIT_SHALLOW    TRUE
        GIT_PROGRESS   TRUE
)

# cpr declares option(BUILD_SHARED_LIBS ... ON), so without this the fetched cpr
# would be a shared library and the SDK's artifacts would carry it as a runtime
# dependency instead of holding it inside. The value is restored right after the
# fetch, so a parent project keeps deciding the linkage of its own targets.
set(KF_SDK_SAVED_BUILD_SHARED_LIBS "${BUILD_SHARED_LIBS}")
set(BUILD_SHARED_LIBS OFF CACHE BOOL "" FORCE)

FetchContent_MakeAvailable(cpr nlohmann_json)

set(BUILD_SHARED_LIBS "${KF_SDK_SAVED_BUILD_SHARED_LIBS}" CACHE BOOL "" FORCE)
```

Create `kf.sdk/CMakeLists.txt`:

```cmake
cmake_minimum_required(VERSION 3.28)
project(kf_sdk VERSION 0.1.0 LANGUAGES CXX)

set(CMAKE_CXX_STANDARD 23)
set(CMAKE_CXX_STANDARD_REQUIRED ON)
set(CMAKE_CXX_EXTENSIONS OFF)

# The static core is linked into the shared C ABI library, so everything it is
# built from has to be position independent - the fetched cpr included.
set(CMAKE_POSITION_INDEPENDENT_CODE ON)

option(KF_SDK_BUILD_TESTS "Build the kf.sdk tests" ON)

find_package(OpenSSL REQUIRED)

include(cmake/FetchDeps.cmake)

add_library(kf_sdk
        src/Config.cpp
)

target_include_directories(kf_sdk PUBLIC
        "${CMAKE_CURRENT_SOURCE_DIR}/include"
)

target_link_libraries(kf_sdk
        PUBLIC nlohmann_json::nlohmann_json
        PRIVATE OpenSSL::SSL OpenSSL::Crypto cpr::cpr
)

if(MSVC)
    target_compile_options(kf_sdk PRIVATE /W4 /utf-8)
else()
    target_compile_options(kf_sdk PRIVATE -Wall -Wextra -Wpedantic)
endif()

if(KF_SDK_BUILD_TESTS)
    add_executable(test_sdk tests/test_sdk.cpp)
    target_link_libraries(test_sdk PRIVATE kf_sdk)
    if(MSVC)
        target_compile_options(test_sdk PRIVATE /W4 /utf-8)
    else()
        target_compile_options(test_sdk PRIVATE -Wall -Wextra -Wpedantic)
    endif()
endif()
```

- [ ] **Step 6: Build and run the test**

Run:

```bash
cmake -S kf.sdk -B kf.sdk/build -DCMAKE_BUILD_TYPE=Release
cmake --build kf.sdk/build --parallel
./kf.sdk/build/test_sdk
```

Expected: PASS — every check prints `[ok]` and the program ends with `All checks passed.`

- [ ] **Step 7: Commit**

```bash
git add kf.sdk
git commit -m "feat(kf.sdk): scaffold the library with its error and configuration vocabulary"
```

---

### Task 2: The protocol vocabulary

**Files:**
- Create: `kf.sdk/include/kf/sdk/Enums.hpp`
- Create: `kf.sdk/src/Enums.cpp`
- Create: `kf.sdk/tests/test_enums.cpp`
- Modify: `kf.sdk/CMakeLists.txt`

**Interfaces:**
- Consumes: nothing.
- Produces: `kf::Direction`, `kf::MainWeapon`, `kf::OffhandItem`, `kf::BonusType`, `kf::Command`; `kf::toString(…)` for each; `kf::parseDirection/parseMainWeapon/parseOffhandItem/parseBonusType/parseCommand` returning `std::optional<…>`.

- [ ] **Step 1: Write the failing test**

Create `kf.sdk/tests/test_enums.cpp`:

```cpp
// The vocabulary of the wire format: the directions, the weapons, the
// offhand items, the bonuses and the five game commands.
//
// The parsers are case-insensitive and never throw - a value the SDK does
// not know is an empty optional, so a new weapon on the server does not
// break a bot.

#include "kf/sdk/Enums.hpp"

#include <iostream>
#include <string>

namespace {

    int failures = 0;

    void check(bool condition, const std::string& what) {
        if (!condition) {
            std::cerr << "[FAIL] " << what << "\n";
            ++failures;
        } else {
            std::cout << "[ok] " << what << "\n";
        }
    }

} // namespace

void test_direction_names() {
    check(kf::toString(kf::Direction::North) == "North", "North");
    check(kf::toString(kf::Direction::East) == "East", "East");
    check(kf::toString(kf::Direction::South) == "South", "South");
    check(kf::toString(kf::Direction::West) == "West", "West");

    check(kf::parseDirection("North") == kf::Direction::North, "North parses");
    check(kf::parseDirection("south") == kf::Direction::South, "the parser ignores the case");
    check(!kf::parseDirection("Up").has_value(), "an unknown direction has no value");
}

void test_weapon_names() {
    check(kf::toString(kf::MainWeapon::Sword) == "Sword", "Sword");
    check(kf::toString(kf::MainWeapon::Spear) == "Spear", "Spear");
    check(kf::toString(kf::MainWeapon::Bow) == "Bow", "Bow");

    check(kf::parseMainWeapon("Bow") == kf::MainWeapon::Bow, "Bow parses");
    check(!kf::parseMainWeapon("Axe").has_value(), "an unknown weapon has no value");
}

void test_offhand_names() {
    check(kf::toString(kf::OffhandItem::Shield) == "Shield", "Shield");
    check(kf::toString(kf::OffhandItem::Hammer) == "Hammer", "Hammer");
    check(kf::toString(kf::OffhandItem::GrapplingHook) == "GrapplingHook", "GrapplingHook");

    check(kf::parseOffhandItem("GrapplingHook") == kf::OffhandItem::GrapplingHook, "GrapplingHook parses");
    check(kf::parseOffhandItem("grapplinghook") == kf::OffhandItem::GrapplingHook, "the parser ignores the case");
    check(!kf::parseOffhandItem("Axe").has_value(), "an unknown offhand item has no value");
}

void test_bonus_names() {
    check(kf::toString(kf::BonusType::Heart) == "Heart", "Heart");
    check(kf::toString(kf::BonusType::Horse) == "Horse", "Horse");
    check(kf::toString(kf::BonusType::Reverse) == "Reverse", "Reverse");
    check(kf::toString(kf::BonusType::Ring) == "Ring", "Ring");
    check(kf::toString(kf::BonusType::Tp) == "Tp", "Tp");
    check(kf::toString(kf::BonusType::Bolt) == "Bolt", "Bolt");
    check(kf::toString(kf::BonusType::Storm) == "Storm", "Storm");

    check(kf::parseBonusType("Tp") == kf::BonusType::Tp, "Tp parses");
    check(!kf::parseBonusType("Dragon").has_value(), "an unknown bonus has no value");
}

void test_command_text() {
    check(kf::toString(kf::Command::Move) == "move", "move");
    check(kf::toString(kf::Command::TurnLeft) == "turn left", "turn left");
    check(kf::toString(kf::Command::TurnRight) == "turn right", "turn right");
    check(kf::toString(kf::Command::HitMain) == "hit_main", "hit_main");
    check(kf::toString(kf::Command::HitOff) == "hit_off", "hit_off");

    check(kf::parseCommand("move") == kf::Command::Move, "move parses");
    check(kf::parseCommand("TURN LEFT") == kf::Command::TurnLeft, "the parser ignores the case");
    check(kf::parseCommand("turn  left") == kf::Command::TurnLeft, "the parser folds the spaces");
    check(kf::parseCommand("hit_main") == kf::Command::HitMain, "hit_main parses");
    check(kf::parseCommand("hit_off") == kf::Command::HitOff, "hit_off parses");
    check(!kf::parseCommand("hit main").has_value(), "the underscore is part of the word");
    check(!kf::parseCommand("hitmain").has_value(), "hitmain is not the command");
    check(!kf::parseCommand("jump").has_value(), "an unknown command has no value");

    // Every command survives the round trip: what toString writes, the parser reads.
    for (const auto command : {kf::Command::Move, kf::Command::TurnLeft, kf::Command::TurnRight,
                               kf::Command::HitMain, kf::Command::HitOff}) {
        check(kf::parseCommand(kf::toString(command)) == command,
              "the command survives the round trip");
    }
}

int main() {
    test_direction_names();
    test_weapon_names();
    test_offhand_names();
    test_bonus_names();
    test_command_text();

    if (failures > 0) {
        std::cerr << failures << " check(s) failed.\n";
        return 1;
    }
    std::cout << "All checks passed.\n";
    return 0;
}
```

- [ ] **Step 2: Run the test to verify it fails**

Run: `cmake --build kf.sdk/build --parallel`

Expected: FAIL — `kf/sdk/Enums.hpp` does not exist.

- [ ] **Step 3: Write the header**

Create `kf.sdk/include/kf/sdk/Enums.hpp`:

```cpp
// The vocabulary of the wire format.
//
// The names here are the names the API sends and the UDP protocol accepts.
// They are the contract with the server, so they live in exactly one place:
// the .NET bot compares against the same strings.

#ifndef KF_SDK_ENUMS_HPP
#define KF_SDK_ENUMS_HPP

#include <optional>
#include <string_view>

namespace kf {

    /// The cardinal directions of the board.
    enum class Direction { North, East, South, West };

    /// The main weapons a fighter can hold.
    enum class MainWeapon { Sword, Spear, Bow };

    /// The offhand items a fighter can hold.
    enum class OffhandItem { Shield, Hammer, GrapplingHook };

    /// The bonus entities on the battlefield.
    enum class BonusType { Heart, Horse, Reverse, Ring, Tp, Bolt, Storm };

    /// The five commands the game protocol accepts.
    enum class Command { Move, TurnLeft, TurnRight, HitMain, HitOff };

    [[nodiscard]] auto toString(Direction value) -> std::string_view;
    [[nodiscard]] auto toString(MainWeapon value) -> std::string_view;
    [[nodiscard]] auto toString(OffhandItem value) -> std::string_view;
    [[nodiscard]] auto toString(BonusType value) -> std::string_view;

    /// The text the UDP packet carries: "move", "turn left", "turn right",
    /// "hit_main", "hit_off" - the grammar of CommandParser.cs on the server.
    [[nodiscard]] auto toString(Command value) -> std::string_view;

    /// The parsers ignore the case and never throw: an unknown value is an
    /// empty optional, so a value the SDK does not know cannot break a bot.
    [[nodiscard]] auto parseDirection(std::string_view text) noexcept -> std::optional<Direction>;
    [[nodiscard]] auto parseMainWeapon(std::string_view text) noexcept -> std::optional<MainWeapon>;
    [[nodiscard]] auto parseOffhandItem(std::string_view text) noexcept -> std::optional<OffhandItem>;
    [[nodiscard]] auto parseBonusType(std::string_view text) noexcept -> std::optional<BonusType>;
    [[nodiscard]] auto parseCommand(std::string_view text) noexcept -> std::optional<Command>;

} // namespace kf

#endif // KF_SDK_ENUMS_HPP
```

- [ ] **Step 4: Write the source**

Create `kf.sdk/src/Enums.cpp`:

```cpp
#include "kf/sdk/Enums.hpp"

#include <algorithm>
#include <cctype>
#include <string>

namespace kf {

    namespace {
        auto equalsIgnoreCase(std::string_view a, std::string_view b) -> bool
        {
            if (a.size() != b.size()) {
                return false;
            }
            for (std::size_t i = 0; i < a.size(); ++i) {
                const auto left = static_cast<unsigned char>(a[i]);
                const auto right = static_cast<unsigned char>(b[i]);
                if (std::tolower(left) != std::tolower(right)) {
                    return false;
                }
            }
            return true;
        }

        /// Compares the text with one command word. The case does not matter and
        /// a run of spaces in the text matches the single space of the word, so
        /// "turn  left" is "turn left". The underscore of "hit_main" is part of
        /// the word: "hit main" is not the command, and neither is "hitmain".
        /// A space between two letters of the same word is a mismatch too.
        ///
        /// The comparison allocates nothing, so the parser cannot throw.
        auto equalsCommand(std::string_view text, std::string_view word) noexcept -> bool
        {
            std::size_t index = 0;
            const auto isSpace = [](char c) {
                return std::isspace(static_cast<unsigned char>(c)) != 0;
            };

            // Only the spaces at the start of a word may be skipped: a space
            // between two letters of the same word is a mismatch.
            bool atWordStart = true;

            for (const auto expected : word) {
                if (expected == ' ') {
                    if (index >= text.size() || !isSpace(text[index])) {
                        return false;
                    }
                    while (index < text.size() && isSpace(text[index])) {
                        ++index;
                    }
                    atWordStart = true;
                    continue;
                }

                if (atWordStart) {
                    while (index < text.size() && isSpace(text[index])) {
                        ++index;
                    }
                    atWordStart = false;
                }
                if (index >= text.size()) {
                    return false;
                }
                if (std::tolower(static_cast<unsigned char>(text[index])) !=
                    std::tolower(static_cast<unsigned char>(expected))) {
                    return false;
                }
                ++index;
            }

            while (index < text.size() && isSpace(text[index])) {
                ++index;
            }
            return index == text.size();
        }
    } // namespace

    auto toString(Direction value) -> std::string_view {
        switch (value) {
            case Direction::North: return "North";
            case Direction::East:  return "East";
            case Direction::South: return "South";
            case Direction::West:  return "West";
        }
        return {};   // a value outside the enum has no name
    }

    auto toString(MainWeapon value) -> std::string_view {
        switch (value) {
            case MainWeapon::Sword: return "Sword";
            case MainWeapon::Spear: return "Spear";
            case MainWeapon::Bow:   return "Bow";
        }
        return {};
    }

    auto toString(OffhandItem value) -> std::string_view {
        switch (value) {
            case OffhandItem::Shield:        return "Shield";
            case OffhandItem::Hammer:        return "Hammer";
            case OffhandItem::GrapplingHook: return "GrapplingHook";
        }
        return {};
    }

    auto toString(BonusType value) -> std::string_view {
        switch (value) {
            case BonusType::Heart:   return "Heart";
            case BonusType::Horse:   return "Horse";
            case BonusType::Reverse: return "Reverse";
            case BonusType::Ring:    return "Ring";
            case BonusType::Tp:      return "Tp";
            case BonusType::Bolt:    return "Bolt";
            case BonusType::Storm:   return "Storm";
        }
        return {};
    }

    auto toString(Command value) -> std::string_view {
        switch (value) {
            case Command::Move:      return "move";
            case Command::TurnLeft:  return "turn left";
            case Command::TurnRight: return "turn right";
            case Command::HitMain:   return "hit_main";
            case Command::HitOff:    return "hit_off";
        }
        return {};
    }

    auto parseDirection(std::string_view text) noexcept -> std::optional<Direction> {
        if (equalsIgnoreCase(text, "North")) return Direction::North;
        if (equalsIgnoreCase(text, "East"))  return Direction::East;
        if (equalsIgnoreCase(text, "South")) return Direction::South;
        if (equalsIgnoreCase(text, "West"))  return Direction::West;
        return std::nullopt;
    }

    auto parseMainWeapon(std::string_view text) noexcept -> std::optional<MainWeapon> {
        if (equalsIgnoreCase(text, "Sword")) return MainWeapon::Sword;
        if (equalsIgnoreCase(text, "Spear")) return MainWeapon::Spear;
        if (equalsIgnoreCase(text, "Bow"))   return MainWeapon::Bow;
        return std::nullopt;
    }

    auto parseOffhandItem(std::string_view text) noexcept -> std::optional<OffhandItem> {
        if (equalsIgnoreCase(text, "Shield"))        return OffhandItem::Shield;
        if (equalsIgnoreCase(text, "Hammer"))        return OffhandItem::Hammer;
        if (equalsIgnoreCase(text, "GrapplingHook")) return OffhandItem::GrapplingHook;
        return std::nullopt;
    }

    auto parseBonusType(std::string_view text) noexcept -> std::optional<BonusType> {
        if (equalsIgnoreCase(text, "Heart"))   return BonusType::Heart;
        if (equalsIgnoreCase(text, "Horse"))   return BonusType::Horse;
        if (equalsIgnoreCase(text, "Reverse")) return BonusType::Reverse;
        if (equalsIgnoreCase(text, "Ring"))    return BonusType::Ring;
        if (equalsIgnoreCase(text, "Tp"))      return BonusType::Tp;
        if (equalsIgnoreCase(text, "Bolt"))    return BonusType::Bolt;
        if (equalsIgnoreCase(text, "Storm"))   return BonusType::Storm;
        return std::nullopt;
    }

    auto parseCommand(std::string_view text) noexcept -> std::optional<Command> {
        if (equalsCommand(text, "move"))       return Command::Move;
        if (equalsCommand(text, "turn left"))  return Command::TurnLeft;
        if (equalsCommand(text, "turn right")) return Command::TurnRight;
        if (equalsCommand(text, "hit_main"))   return Command::HitMain;
        if (equalsCommand(text, "hit_off"))    return Command::HitOff;
        return std::nullopt;
    }

} // namespace kf
```

- [ ] **Step 5: Register the sources and the test in CMake**

In `kf.sdk/CMakeLists.txt`, add `src/Enums.cpp` to the `add_library(kf_sdk …)` list, and add the test after `test_sdk`:

```cmake
    add_executable(test_enums tests/test_enums.cpp)
    target_link_libraries(test_enums PRIVATE kf_sdk)
    if(MSVC)
        target_compile_options(test_enums PRIVATE /W4 /utf-8)
    else()
        target_compile_options(test_enums PRIVATE -Wall -Wextra -Wpedantic)
    endif()
```

- [ ] **Step 6: Build and run the tests**

Run:

```bash
cmake --build kf.sdk/build --parallel
./kf.sdk/build/test_sdk && ./kf.sdk/build/test_enums
```

Expected: PASS — both programs end with `All checks passed.`

- [ ] **Step 7: Commit**

```bash
git add kf.sdk
git commit -m "feat(kf.sdk): add the protocol vocabulary - directions, weapons, bonuses and commands"
```

---

### Task 3: The models, moved out of the client

**Files:**
- Move: `kf.client/include/models/MatchState.h` → `kf.sdk/include/kf/sdk/Models.hpp`
- Move: `kf.client/include/models/UdpPacket.h` → `kf.sdk/include/kf/sdk/UdpPacket.hpp`
- Move: `kf.client/tests/test_models.cpp` → `kf.sdk/tests/test_models.cpp`
- Modify: `kf.sdk/CMakeLists.txt`
- Modify: `kf.client/CMakeLists.txt` (remove `test_models` for now — the migration plan restores it)

**Interfaces:**
- Consumes: nothing.
- Produces: `kf::Position`, `kf::FighterState`, `kf::BonusState`, `kf::MatchState`, `kf::MatchEvent`, `kf::MatchEventFrame`, `kf::LobbyJoin`, `kf::LobbyPlayer`, `kf::LobbyStatus`, `kf::AuthSession`; `kf::UdpPacket` with `toJson()` / `fromJson()`; the checked parsers `kf::parseMatchState`, `kf::parseMatchEventFrame`, `kf::parseMatchStateText`, `kf::parseMatchEventFrameText`.

- [ ] **Step 1: Move the files**

```bash
git mv kf.client/include/models/MatchState.h kf.sdk/include/kf/sdk/Models.hpp
git mv kf.client/include/models/UdpPacket.h kf.sdk/include/kf/sdk/UdpPacket.hpp
git mv kf.client/tests/test_models.cpp kf.sdk/tests/test_models.cpp
```

- [ ] **Step 2: Rename the namespace in the moved headers**

In `kf.sdk/include/kf/sdk/Models.hpp`:

- the guard becomes `#ifndef KF_SDK_MODELS_HPP` / `#define KF_SDK_MODELS_HPP` / `#endif // KF_SDK_MODELS_HPP`
- `namespace models {` becomes `namespace kf {`
- the closing comment becomes `} // namespace kf`
- the header comment keeps its meaning; replace the first line with:
  `// The mirror of the match state the API streams. The names follow the camelCase the`
  `// API produces, so a frame can be parsed with nlohmann's get<>() without a`
  `// translation layer.`

In `kf.sdk/include/kf/sdk/UdpPacket.hpp`:

- the guard becomes `KF_SDK_UDPPACKET_HPP`
- `namespace models {` becomes `namespace kf {`
- the closing comment becomes `} // namespace kf`

- [ ] **Step 3: Append the lobby models and the session to Models.hpp**

Insert before the closing `} // namespace kf` of `kf.sdk/include/kf/sdk/Models.hpp`:

```cpp
    /// What the lobby's long poll answers. The server sends the message of its
    /// own, so a caller can show it as it is.
    struct LobbyJoin {
        bool success{};
        std::string message;
        std::string matchId;    // empty when no match started
        std::string opponent;   // empty when no match started
    };

    /// One challenger the lobby reports.
    struct LobbyPlayer {
        std::string name;
        bool isReady{};
        std::string status;
        std::string lastActive;   // an ISO-8601 timestamp
        std::string readySince;   // an ISO-8601 timestamp, empty when never
        std::string avatarUrl;
        std::string matchId;      // empty when the player is not fighting
        std::string opponent;     // empty when the player is not fighting
    };

    /// What `GET /api/lobby/status` reports.
    struct LobbyStatus {
        int waitingCount{};
        std::vector<std::string> queue;
        std::vector<LobbyPlayer> players;
    };

    /// What a fight needs: the bearer token for the protected endpoints, the
    /// OTP seed the game commands are signed with, and the name of the
    /// challenger the session belongs to.
    struct AuthSession {
        std::string name;
        std::string jwt;
        std::string otpSeed;
    };
```

- [ ] **Step 4: Make the parsing incapable of throwing**

The SDK promises that no exception crosses a public boundary, and the design spec also wants
nlohmann's `get<>()` to work on the models. Both hold only if the `from_json` functions cannot
throw - and they cannot, if one implementation owns the wire shape instead of two copies of it.

**One implementation, in `kf.sdk/src/Models.cpp`.** The per-struct parsers validate the payload
and fill the struct, and they answer with `ErrorCode::Protocol` when the shape does not fit:

```cpp
namespace detail {
    [[nodiscard]] auto parsePosition(const nlohmann::json& json) -> Result<Position>;
    [[nodiscard]] auto parseFighterState(const nlohmann::json& json) -> Result<FighterState>;
    [[nodiscard]] auto parseBonusState(const nlohmann::json& json) -> Result<BonusState>;
    [[nodiscard]] auto parseMatchEvent(const nlohmann::json& json) -> Result<MatchEvent>;
}
```

They must not use `.at()` or `get_to` on a possibly-missing key: use `find()` plus a type check
and report the problem themselves. A missing or mistyped field is a protocol error whose message
names the field - never a payload body, a secret or a token.

**The public entry points** are the checked way in:

```cpp
[[nodiscard]] auto parseMatchState(const nlohmann::json& json) -> Result<MatchState>;
[[nodiscard]] auto parseMatchEventFrame(const nlohmann::json& json) -> Result<MatchEventFrame>;
[[nodiscard]] auto parseMatchStateText(std::string_view text) -> Result<MatchState>;
[[nodiscard]] auto parseMatchEventFrameText(std::string_view text) -> Result<MatchEventFrame>;
```

The `Text` variants carry their own name rather than overloading on the argument type: both
`std::string_view` and `nlohmann::json` are reachable from a string literal, so an overload
would be ambiguous. They own the JSON-syntax error, whose message contains the word "JSON".

**The `from_json` functions become thin adapters** that delegate to the parsers and cannot
throw. `from_json` has no error channel, so it is best-effort: on a mismatch the target keeps
its defaults, and the caller that needs to know uses the parsers above.

```cpp
inline void from_json(const nlohmann::json& j, MatchState& s) {
    if (const auto parsed = parseMatchState(j)) s = *parsed;
}
```

The header's leading comment must point at `parseMatchState` / `parseMatchEventFrame`, not at
`get<>()`, so that a reader is not sent to the best-effort path by accident.

**The exception safety of the public entry points.** No exception may escape:

```cpp
catch (const std::bad_alloc&)  -> ErrorCode::OutOfMemory
catch (...)                    -> ErrorCode::Protocol
```

An allocation failure is not a protocol error, so `ErrorCode::OutOfMemory` is added to the
vocabulary (at the end of the enum, so the existing values do not move).

The required fields and their JSON types are fixed by the API's own DTOs
(`kf.api/Models/Responses/MatchStateResponses.cs`, serialized camelCase) and by the fixture in
`kf.sdk/tests/test_models.cpp`. The test that asserts "a frame without its fields throws" is
wrong under this design and becomes "a frame without its fields does not throw"; the checked
path gets its own tests instead.

- [ ] **Step 5: Fix the includes in the moved test**

In `kf.sdk/tests/test_models.cpp`, replace `#include "models/MatchState.h"` with `#include "kf/sdk/Models.hpp"`.

- [ ] **Step 6: Register the sources and the test in CMake**

The models are no longer header-only: the parsing that validates the payload lives in
`kf.sdk/src/Models.cpp`, so add it to the library's sources:

```cmake
add_library(kf_sdk STATIC
        src/Config.cpp
        src/Enums.cpp
        src/Models.cpp
)
```

Add the test instead:

```cmake
    add_executable(test_models tests/test_models.cpp)
    target_link_libraries(test_models PRIVATE kf_sdk)
    if(MSVC)
        target_compile_options(test_models PRIVATE /W4 /utf-8)
    else()
        target_compile_options(test_models PRIVATE -Wall -Wextra -Wpedantic)
    endif()
```

In `kf.client/CMakeLists.txt`, remove the `test_models` target — its source has moved.

**The SDK owns the dependency fetching from here on.** The client's
`include(cmake/FetchDeps.cmake)` would populate cpr and nlohmann-json a second time, and
two `FetchContent_MakeAvailable` calls for the same content in one build are a CMake
error. So the client picks up the SDK — which fetches the dependencies — and drops its own
fetching:

```cmake
# The protocol lives in the SDK: the client keeps the CLI, the configuration,
# the board and the avatar upload. The SDK fetches cpr and nlohmann-json, so
# the client does not fetch them a second time.
add_subdirectory(${CMAKE_CURRENT_SOURCE_DIR}/../kf.sdk ${CMAKE_CURRENT_BINARY_DIR}/kf_sdk_build)
```

Delete the client's `include(cmake/FetchDeps.cmake)` line and its
`kf.client/cmake/FetchDeps.cmake` file. The targets `cpr::cpr` and
`nlohmann_json::nlohmann_json` are global in CMake, so the client keeps using them — the
`kf_client` and `test_config` targets still link `nlohmann_json::nlohmann_json`, and the
client's own `src/http/CprHttpClient.cpp` still links `cpr::cpr` until the migration
rewrites it.

And in `kf.client/include/services/MatchService.h` replace `#include "models/MatchState.h"`
with `#include "kf/sdk/Models.hpp"`, and in `kf.client/src/services/MatchService.cpp`
replace `models::MatchState` with `kf::MatchState` and `models::MatchEventFrame` with
`kf::MatchEventFrame`.

The client's `kf_client` target keeps compiling `src/services/MatchService.cpp` — the
models are header-only, so there is no `src/models` to move.

- [ ] **Step 7: Build and run the test**

Run:

```bash
cmake -S kf.sdk -B kf.sdk/build -DCMAKE_BUILD_TYPE=Release
cmake --build kf.sdk/build --parallel
./kf.sdk/build/test_models
```

Expected: PASS — the moved checks still pass, unchanged.

- [ ] **Step 8: Commit**

```bash
git add kf.sdk kf.client
git commit -m "refactor(kf.sdk): move the match models and the UDP packet out of the client"
```

---

### Task 4: The crypto primitives, moved out of the client

**Files:**
- Move: `kf.client/include/crypto/*` → `kf.sdk/include/kf/sdk/crypto/*`
- Move: `kf.client/src/crypto/*` → `kf.sdk/src/crypto/*`
- Move: `kf.client/tests/test_otp.cpp` → `kf.sdk/tests/test_otp.cpp`
- Modify: `kf.sdk/CMakeLists.txt`
- Modify: `kf.client/CMakeLists.txt`

**Interfaces:**
- Consumes: nothing.
- Produces: `kf::crypto::base32Encode`, `base32Decode`, `base64Encode`, `base64Decode`, `base64UrlDecode`, `OtpService` (with `generateTotp`, `generateHotp`, `resolveSeedBytes`), `ClientKeyManager`, `IRsaEncryptor`, `OpensslRsaEncryptor`, `AesGcmDecryptor`.

- [ ] **Step 1: Move the files**

```bash
mkdir -p kf.sdk/include/kf/sdk/crypto kf.sdk/src/crypto
git mv kf.client/include/crypto/Base32.h              kf.sdk/include/kf/sdk/crypto/Base32.h
git mv kf.client/include/crypto/Base64.h              kf.sdk/include/kf/sdk/crypto/Base64.h
git mv kf.client/include/crypto/OtpService.h          kf.sdk/include/kf/sdk/crypto/OtpService.h
git mv kf.client/include/crypto/ClientKeyManager.h    kf.sdk/include/kf/sdk/crypto/ClientKeyManager.h
git mv kf.client/include/crypto/IRsaEncryptor.h       kf.sdk/include/kf/sdk/crypto/IRsaEncryptor.h
git mv kf.client/include/crypto/OpensslRsaEncryptor.h kf.sdk/include/kf/sdk/crypto/OpensslRsaEncryptor.h
git mv kf.client/include/crypto/AesGcmDecryptor.h     kf.sdk/include/kf/sdk/crypto/AesGcmDecryptor.h
git mv kf.client/include/crypto/JwtPayload.h         kf.sdk/include/kf/sdk/crypto/JwtPayload.h
git mv kf.client/src/crypto/Base32.cpp              kf.sdk/src/crypto/Base32.cpp
git mv kf.client/src/crypto/Base64.cpp              kf.sdk/src/crypto/Base64.cpp
git mv kf.client/src/crypto/OtpService.cpp          kf.sdk/src/crypto/OtpService.cpp
git mv kf.client/src/crypto/ClientKeyManager.cpp    kf.sdk/src/crypto/ClientKeyManager.cpp
git mv kf.client/src/crypto/OpensslRsaEncryptor.cpp kf.sdk/src/crypto/OpensslRsaEncryptor.cpp
git mv kf.client/src/crypto/AesGcmDecryptor.cpp     kf.sdk/src/crypto/AesGcmDecryptor.cpp
git mv kf.client/src/crypto/JwtPayload.cpp          kf.sdk/src/crypto/JwtPayload.cpp
git mv kf.client/tests/test_otp.cpp kf.sdk/tests/test_otp.cpp
```

- [ ] **Step 2: Rename the namespace and the guards**

In every moved header and source:

- `namespace crypto {` → `namespace kf::crypto {`
- the closing comment `} // namespace crypto` → `} // namespace kf::crypto`
- the guards become `KF_SDK_CRYPTO_<NAME>_HPP` (for example `KF_SDK_CRYPTO_BASE32_HPP`, `KF_SDK_CRYPTO_OTPSERVICE_HPP`, `KF_SDK_CRYPTO_CLIENTKEYMANAGER_HPP`, `KF_SDK_CRYPTO_IRSAENCRYPTOR_HPP`, `KF_SDK_CRYPTO_OPENSSLRSAENCRYPTOR_HPP`, `KF_SDK_CRYPTO_AESGCMDECRYPTOR_HPP`, `KF_SDK_CRYPTO_BASE64_HPP`, `KF_SDK_CRYPTO_JWTPAYLOAD_HPP`)

In the moved sources, the `#include` lines become:

```cpp
#include "kf/sdk/crypto/Base32.h"
#include "kf/sdk/crypto/Base64.h"
#include "kf/sdk/crypto/OtpService.h"
#include "kf/sdk/crypto/ClientKeyManager.h"
#include "kf/sdk/crypto/IRsaEncryptor.h"
#include "kf/sdk/crypto/OpensslRsaEncryptor.h"
#include "kf/sdk/crypto/AesGcmDecryptor.h"
#include "kf/sdk/crypto/JwtPayload.h"
```

- [ ] **Step 3: Fix the includes in the moved test**

In `kf.sdk/tests/test_otp.cpp`, replace the crypto includes with:

```cpp
#include "kf/sdk/crypto/OtpService.h"
#include "kf/sdk/crypto/Base32.h"
#include "kf/sdk/crypto/Base64.h"
```

- [ ] **Step 4: Register the sources and the test in CMake**

In `kf.sdk/CMakeLists.txt`, add to `add_library(kf_sdk …)`:

```
        src/crypto/Base32.cpp
        src/crypto/Base64.cpp
        src/crypto/OtpService.cpp
        src/crypto/ClientKeyManager.cpp
        src/crypto/OpensslRsaEncryptor.cpp
        src/crypto/AesGcmDecryptor.cpp
        src/crypto/JwtPayload.cpp
```

and add the test:

```cmake
    add_executable(test_otp tests/test_otp.cpp)
    target_link_libraries(test_otp PRIVATE kf_sdk)
    if(MSVC)
        target_compile_options(test_otp PRIVATE /W4 /utf-8)
    else()
        target_compile_options(test_otp PRIVATE -Wall -Wextra -Wpedantic)
    endif()
```

In `kf.client/CMakeLists.txt`, remove `src/crypto/*.cpp` from the `kf_client` target and remove the `test_otp` target — both moved. The client then gets the crypto through the SDK: add `target_link_libraries(kf_client PRIVATE kf_sdk)`.

- [ ] **Step 5: Build and run the test**

Run:

```bash
cmake --build kf.sdk/build --parallel
./kf.sdk/build/test_otp
```

Expected: PASS — the RFC 4226 / RFC 6238 vectors still pass, unchanged.

- [ ] **Step 6: Commit**

```bash
git add kf.sdk kf.client
git commit -m "refactor(kf.sdk): move the crypto primitives - Base32, Base64, TOTP, RSA and AES-GCM"
```

---

### Task 5: The HTTP transport and the event stream, moved out of the client

**Files:**
- Move: `kf.client/include/http/IHttpClient.h` → `kf.sdk/include/kf/sdk/http/IHttpClient.hpp`
- Move: `kf.client/include/http/CprHttpClient.h` → `kf.sdk/include/kf/sdk/http/CprHttpClient.hpp`
- Move: `kf.client/include/http/SseFrameParser.h` → `kf.sdk/include/kf/sdk/http/SseFrameParser.hpp`
- Move: `kf.client/include/http/SseOutcome.h` → `kf.sdk/include/kf/sdk/http/SseOutcome.hpp`
- Move: `kf.client/src/http/CprHttpClient.cpp` → `kf.sdk/src/http/CprHttpClient.cpp`
- Move: `kf.client/src/http/SseFrameParser.cpp` → `kf.sdk/src/http/SseFrameParser.cpp`
- Move: `kf.client/src/http/SseOutcome.cpp` → `kf.sdk/src/http/SseOutcome.cpp`
- Create: `kf.sdk/include/kf/sdk/http/IEventStream.hpp`
- Create: `kf.sdk/include/kf/sdk/http/CprEventStream.hpp`
- Create: `kf.sdk/src/http/CprEventStream.cpp`
- Move: `kf.client/tests/test_sse.cpp` → `kf.sdk/tests/test_sse.cpp`
- Modify: `kf.sdk/CMakeLists.txt`, `kf.client/CMakeLists.txt`

**Interfaces:**
- Consumes: `kf::Error`, `kf::Result<T>`.
- Produces: `kf::http::HttpResponse`, `MultipartFile`, `IHttpClient` (`get`, `post`, `postMultipart`), `CprHttpClient`, `SseFrameParser`, `SseOutcome`, `describeStreamOutcome`, `IEventStream`, `CprEventStream`.

- [ ] **Step 1: Move the files**

```bash
mkdir -p kf.sdk/include/kf/sdk/http kf.sdk/src/http
git mv kf.client/include/http/IHttpClient.h     kf.sdk/include/kf/sdk/http/IHttpClient.hpp
git mv kf.client/include/http/CprHttpClient.h   kf.sdk/include/kf/sdk/http/CprHttpClient.hpp
git mv kf.client/include/http/SseFrameParser.h  kf.sdk/include/kf/sdk/http/SseFrameParser.hpp
git mv kf.client/include/http/SseOutcome.h      kf.sdk/include/kf/sdk/http/SseOutcome.hpp
git mv kf.client/src/http/CprHttpClient.cpp     kf.sdk/src/http/CprHttpClient.cpp
git mv kf.client/src/http/SseFrameParser.cpp    kf.sdk/src/http/SseFrameParser.cpp
git mv kf.client/src/http/SseOutcome.cpp        kf.sdk/src/http/SseOutcome.cpp
git mv kf.client/tests/test_sse.cpp             kf.sdk/tests/test_sse.cpp
```

`kf.client/include/http/SseClient.h` and `kf.client/src/http/SseClient.cpp` are **not** deleted
in this task: the client's CLI still reads its stream through them until the migration plan
rewrites the CLI. The client's copy is temporary duplication — the SDK's `CprEventStream` is
the one that stays.

- [ ] **Step 2: Rename the namespace, the guards and the error type**

In every moved header and source:

- `namespace http {` → `namespace kf::http {`
- the closing comment becomes `} // namespace kf::http`
- the guards become `KF_SDK_HTTP_<NAME>_HPP`
- the `#include` lines become `#include "kf/sdk/http/<Name>.hpp"`

The HTTP client now reports failures through the SDK's error type instead of a bare string. In `kf.sdk/include/kf/sdk/http/IHttpClient.hpp`:

```cpp
#include "kf/sdk/Error.hpp"

namespace kf::http {

    struct HttpResponse {
        int status{};
        std::string body;
    };

    /// A single file part of a multipart/form-data request.
    struct MultipartFile {
        std::string fieldName;
        std::string fileName;
        std::string contentType;
        std::vector<std::byte> data;
    };

    class IHttpClient {
    public:
        virtual ~IHttpClient() = default;

        /// Gets a URL. When `bearerToken` is not empty it travels as
        /// "Authorization: Bearer <token>" - the protected endpoints need it.
        [[nodiscard]] virtual auto get(std::string_view url,
                                       std::string_view bearerToken = {}) -> Result<HttpResponse> = 0;

        /// Posts a body. When `bearerToken` is not empty it travels as
        /// "Authorization: Bearer <token>".
        [[nodiscard]] virtual auto post(std::string_view url, std::string body,
                                        std::string_view contentType,
                                        std::string_view bearerToken = {}) -> Result<HttpResponse> = 0;

        /// Posts one file part as multipart/form-data with a bearer token.
        [[nodiscard]] virtual auto postMultipart(std::string_view url,
                                                const MultipartFile& file,
                                                std::string_view bearerToken) -> Result<HttpResponse> = 0;
    };

} // namespace kf::http
```

In `kf.sdk/src/http/CprHttpClient.cpp`, the three failures become:

```cpp
        if (r.error.code != cpr::ErrorCode::OK) {
            return std::unexpected(makeError(ErrorCode::Transport,
                                             std::format("GET {} failed: {}", url, r.error.message)));
        }
```

(and the same shape for `POST` — the POST branch names the method in its message).

The bearer token travels as a header, and only when it is not empty:

```cpp
    auto CprHttpClient::get(std::string_view url, std::string_view bearerToken)
        -> Result<HttpResponse>
    {
        auto request = cpr::Get(cpr::Url{std::string{url}});
        if (!bearerToken.empty()) {
            request.Header["Authorization"] = "Bearer " + std::string{bearerToken};
        }

        const auto r = request;
        if (r.error.code != cpr::ErrorCode::OK) {
            return std::unexpected(makeError(ErrorCode::Transport,
                                             std::format("GET {} failed: {}", url, r.error.message)));
        }
        return HttpResponse{static_cast<int>(r.status_code), std::move(r.text)};
    }
```

- [ ] **Step 3: Replace `SseClient` with the event-stream interface**

Create `kf.sdk/include/kf/sdk/http/IEventStream.hpp`:

```cpp
// The Server-Sent Events stream the API serves for a match.
//
// The interface is the seam: the match stream of the SDK reads through it, so
// a test can push frames without a server, and the cpr implementation stays
// the one that talks to the network.

#ifndef KF_SDK_HTTP_IEVENTSTREAM_HPP
#define KF_SDK_HTTP_IEVENTSTREAM_HPP

#include "kf/sdk/http/SseOutcome.hpp"

#include <functional>
#include <string_view>

namespace kf::http {

    class IEventStream {
    public:
        virtual ~IEventStream() = default;

        /// The handler receives the payload of every frame. It runs on the
        /// thread that called run().
        using FrameHandler = std::function<void(std::string_view frame)>;

        /// Reads the stream until it ends. It blocks for as long as the server
        /// keeps the connection open, so it belongs on a thread of its own.
        ///
        /// The outcome carries the HTTP status the server answered - 200 when
        /// the stream ran, 404 for a match that does not exist, 0 when the
        /// server was never reached - or the transport error that ended the
        /// transfer. A transport error replaces the status on purpose:
        /// libcurl keeps the last status it saw, so a stream that died half
        /// way still says 200, and only the error tells the truth.
        [[nodiscard]] virtual auto run(const FrameHandler& handler) -> SseOutcome = 0;
    };

} // namespace kf::http

#endif // KF_SDK_HTTP_IEVENTSTREAM_HPP
```

Create `kf.sdk/include/kf/sdk/http/CprEventStream.hpp`:

```cpp
#ifndef KF_SDK_HTTP_CPREVENTSTREAM_HPP
#define KF_SDK_HTTP_CPREVENTSTREAM_HPP

#include "kf/sdk/http/IEventStream.hpp"

#include <string>

namespace kf::http {

    /// The cpr-backed event stream. The URL is the one the API serves the
    /// match's events on.
    class CprEventStream final : public IEventStream {
    public:
        explicit CprEventStream(std::string url);

        [[nodiscard]] auto run(const FrameHandler& handler) -> SseOutcome override;

    private:
        std::string _url;
    };

} // namespace kf::http

#endif // KF_SDK_HTTP_CPREVENTSTREAM_HPP
```

Create `kf.sdk/src/http/CprEventStream.cpp`:

```cpp
#include "kf/sdk/http/CprEventStream.hpp"
#include "kf/sdk/http/SseFrameParser.hpp"

#include <cpr/cpr.h>

namespace kf::http {

    CprEventStream::CprEventStream(std::string url) : _url(std::move(url)) {}

    auto CprEventStream::run(const FrameHandler& handler) -> SseOutcome {
        SseFrameParser parser;

        // CPR hands the received chunks to the callback as they arrive. The
        // callback returning false would abort the transfer, so it always
        // returns true.
        const auto response = cpr::Get(
            cpr::Url{_url},
            cpr::Header{{"Accept", "text/event-stream"}},
            cpr::WriteCallback{[&parser, &handler](std::string data, intptr_t) {
                for (const auto& frame : parser.feed(data)) {
                    handler(frame);
                }
                return true;
            }},
            // A timeout of zero is no timeout - the stream stays open for as
            // long as the match lasts.
            cpr::Timeout{0}
        );

        // cpr fills `error` from the curl error code only - an HTTP status
        // never reaches it. A 404 therefore arrives with `error.code == OK`,
        // and only a real transport failure - a refused connection, a stream
        // that was reset in the middle - lands here.
        if (response.error.code != cpr::ErrorCode::OK) {
            return std::unexpected(response.error.message);
        }

        return static_cast<int>(response.status_code);
    }

} // namespace kf::http
```

The client's `SseClient` stays on disk for now — the client's CLI still reads its stream
through it until the migration plan rewrites the CLI. The SDK's `CprEventStream` is the one
that stays permanently.

- [ ] **Step 4: Fix the moved test**

In `kf.sdk/tests/test_sse.cpp`, replace the includes with:

```cpp
#include "kf/sdk/http/SseFrameParser.hpp"
#include "kf/sdk/http/SseOutcome.hpp"
```

The test also reads the sources of the project to find them no matter where the executable runs. Replace its `KF_CLIENT_SOURCE_DIR` define with a `KF_SDK_SOURCE_DIR` one — the CMake define in Task 5's Step 6.

- [ ] **Step 5: Register the sources and the test in CMake**

In `kf.sdk/CMakeLists.txt`, add to `add_library(kf_sdk …)`:

```
        src/http/CprHttpClient.cpp
        src/http/CprEventStream.cpp
        src/http/SseFrameParser.cpp
        src/http/SseOutcome.cpp
```

and add the test:

```cmake
    add_executable(test_sse tests/test_sse.cpp)
    target_link_libraries(test_sse PRIVATE kf_sdk)
    if(MSVC)
        target_compile_options(test_sse PRIVATE /W4 /utf-8)
    else()
        target_compile_options(test_sse PRIVATE -Wall -Wextra -Wpedantic)
    endif()

    # The source guard of the test reads the sources of the project, so the tests
    # know where they are no matter where the executable is started from.
    file(TO_CMAKE_PATH "${CMAKE_CURRENT_SOURCE_DIR}" KF_SDK_SOURCE_DIR)
    target_compile_definitions(test_sse PRIVATE KF_SDK_SOURCE_DIR="${KF_SDK_SOURCE_DIR}")
```

In `kf.client/CMakeLists.txt`: remove `src/http/CprHttpClient.cpp`, `src/http/SseClient.cpp`, `src/http/SseFrameParser.cpp` and `src/http/SseOutcome.cpp` from the `kf_client` target, and remove the `test_sse` target. The client keeps its `SseClient` usage for now — the migration plan rewrites `CliApp` against the new API; until then the client keeps its own copy of the stream reader. **To keep the client compiling in this task, leave `kf.client/include/http/SseClient.h` and `kf.client/src/http/SseClient.cpp` in place and out of the `git rm` above** — the migration plan deletes them.

- [ ] **Step 6: Build and run the test**

Run:

```bash
cmake --build kf.sdk/build --parallel
./kf.sdk/build/test_sse
```

Expected: PASS — the frame parser and the outcome rules behave exactly as before.

- [ ] **Step 7: Commit**

```bash
git add kf.sdk kf.client
git commit -m "refactor(kf.sdk): move the HTTP transport and split the SSE client into an interface"
```

---

### Task 6: The UDP transport and the command packet, moved out of the client

**Files:**
- Move: `kf.client/include/udp/IUdpClient.h` → `kf.sdk/include/kf/sdk/udp/IUdpClient.hpp`
- Move: `kf.client/include/udp/UdpClient.h` → `kf.sdk/include/kf/sdk/udp/UdpClient.hpp`
- Move: `kf.client/src/udp/UdpClient.cpp` → `kf.sdk/src/udp/UdpClient.cpp`
- Move: `kf.client/tests/test_udp.cpp` → `kf.sdk/tests/test_udp.cpp`
- Modify: `kf.sdk/CMakeLists.txt`, `kf.client/CMakeLists.txt`

**Interfaces:**
- Consumes: `kf::crypto::OtpService`, `kf::Error`, `kf::Result<T>`.
- Produces: `kf::udp::IUdpClient`, `kf::udp::UdpClient`, `kf::UdpPacket`.

- [ ] **Step 1: Move the files**

```bash
mkdir -p kf.sdk/include/kf/sdk/udp kf.sdk/src/udp
git mv kf.client/include/udp/IUdpClient.h kf.sdk/include/kf/sdk/udp/IUdpClient.hpp
git mv kf.client/include/udp/UdpClient.h   kf.sdk/include/kf/sdk/udp/UdpClient.hpp
git mv kf.client/src/udp/UdpClient.cpp     kf.sdk/src/udp/UdpClient.cpp
git mv kf.client/tests/test_udp.cpp        kf.sdk/tests/test_udp.cpp
```

- [ ] **Step 2: Rename the namespace, the guards and the error type**

In every moved file:

- `namespace udp {` → `namespace kf::udp {`
- the closing comment becomes `} // namespace kf::udp`
- the guards become `KF_SDK_UDP_IUDPCLIENT_HPP` and `KF_SDK_UDP_UDPCLIENT_HPP`
- the includes become `#include "kf/sdk/udp/IUdpClient.hpp"` and `#include "kf/sdk/udp/UdpClient.hpp"`

In `kf.sdk/include/kf/sdk/udp/IUdpClient.hpp`, the failures become the SDK's error type:

```cpp
#include "kf/sdk/Error.hpp"

namespace kf::udp {

    class IUdpClient {
    public:
        virtual ~IUdpClient() = default;

        [[nodiscard]] virtual auto send(const std::string& host, int port,
                                        std::span<const std::byte> data) -> Result<size_t> = 0;

        [[nodiscard]] virtual auto send(const std::string& host, int port,
                                        std::string_view message) -> Result<size_t> = 0;
    };

} // namespace kf::udp
```

- [ ] **Step 3: Fix the moved test**

In `kf.sdk/tests/test_udp.cpp`, the includes become:

```cpp
#include "kf/sdk/UdpPacket.hpp"
#include "kf/sdk/crypto/OtpService.h"
```

The command-validation checks of the old test move to Task 8 (`test_command.cpp`) — the command service is new code there. Delete the `isStandardGameCommand` checks from `test_udp.cpp` and keep the packet and OTP checks.

- [ ] **Step 4: Register the sources and the test in CMake**

In `kf.sdk/CMakeLists.txt`, add `src/udp/UdpClient.cpp` to the library and add:

```cmake
    add_executable(test_udp tests/test_udp.cpp)
    target_link_libraries(test_udp PRIVATE kf_sdk)
    if(MSVC)
        target_compile_options(test_udp PRIVATE /W4 /utf-8)
    else()
        target_compile_options(test_udp PRIVATE -Wall -Wextra -Wpedantic)
    endif()
```

In `kf.client/CMakeLists.txt`: remove `src/udp/UdpClient.cpp` from the `kf_client` target and remove the `test_udp` target.

- [ ] **Step 5: Build and run the test**

Run:

```bash
cmake --build kf.sdk/build --parallel
./kf.sdk/build/test_udp
```

Expected: PASS.

- [ ] **Step 6: Commit**

```bash
git add kf.sdk kf.client
git commit -m "refactor(kf.sdk): move the UDP transport and the game-command packet"
```

---

### Task 7: The auth client

**Files:**
- Create: `kf.sdk/include/kf/sdk/AuthClient.hpp`
- Create: `kf.sdk/src/AuthClient.cpp`
- Create: `kf.sdk/tests/support/FakeHttpClient.hpp`
- Create: `kf.sdk/tests/test_auth.cpp`
- Modify: `kf.sdk/CMakeLists.txt`

**Interfaces:**
- Consumes: `kf::Config`, `kf::http::IHttpClient`, `kf::crypto::*`, `kf::AuthSession`, `kf::Result<T>`.
- Produces: `kf::AuthClient::createChallenger(name, secret) -> Result<std::string>` (the new challenger's id), `kf::AuthClient::login(name, secret) -> Result<AuthSession>`.

- [ ] **Step 1: Write the test support**

Create `kf.sdk/tests/support/FakeHttpClient.hpp`:

```cpp
// The HTTP client the tests use instead of the network. A responder decides
// what every call answers; the calls themselves are recorded, so a test can
// check what was sent.

#ifndef KF_SDK_TESTS_FAKEHTTPCLIENT_HPP
#define KF_SDK_TESTS_FAKEHTTPCLIENT_HPP

#include "kf/sdk/http/IHttpClient.hpp"

#include <functional>
#include <string>
#include <vector>

namespace kf::test {

    class FakeHttpClient final : public http::IHttpClient {
    public:
        struct Call {
            std::string method;
            std::string url;
            std::string body;
            std::string contentType;
            std::string bearerToken;
        };

        /// Answers a call. The responder sees the method and the URL.
        using Responder = std::function<http::HttpResponse(const std::string& method,
                                                           const std::string& url,
                                                           const std::string& body)>;

        std::vector<Call> calls;
        Responder responder;

        [[nodiscard]] auto get(std::string_view url, std::string_view bearerToken = {})
            -> Result<http::HttpResponse> override {
            calls.push_back({.method = "GET", .url = std::string{url},
                             .bearerToken = std::string{bearerToken}});
            if (!responder) {
                return std::unexpected(makeError(ErrorCode::Transport, "no responder configured"));
            }
            return responder("GET", std::string{url}, {});
        }

        [[nodiscard]] auto post(std::string_view url, std::string body,
                                std::string_view contentType,
                                std::string_view bearerToken = {})
            -> Result<http::HttpResponse> override {
            calls.push_back({.method = "POST", .url = std::string{url}, .body = std::move(body),
                             .contentType = std::string{contentType},
                             .bearerToken = std::string{bearerToken}});
            if (!responder) {
                return std::unexpected(makeError(ErrorCode::Transport, "no responder configured"));
            }
            return responder("POST", std::string{url}, body);
        }

        [[nodiscard]] auto postMultipart(std::string_view url, const http::MultipartFile& file,
                                        std::string_view bearerToken) -> Result<http::HttpResponse> override {
            calls.push_back({.method = "POST", .url = std::string{url},
                             .bearerToken = std::string{bearerToken}});
            if (!responder) {
                return std::unexpected(makeError(ErrorCode::Transport, "no responder configured"));
            }
            return responder("POST", std::string{url}, {});
        }
    };

} // namespace kf::test

#endif // KF_SDK_TESTS_FAKEHTTPCLIENT_HPP
```

- [ ] **Step 2: Write the failing test**

Create `kf.sdk/tests/test_auth.cpp`:

```cpp
// The auth handshake: the public key, the sealed envelope, the decrypted
// answer and the session it carries.
//
// The login is exercised against a fake HTTP client that answers with a
// payload the test encrypted itself, so no server and no key pair of the
// server's own is needed.

#include "kf/sdk/AuthClient.hpp"
#include "kf/sdk/crypto/AesGcmDecryptor.h"
#include "kf/sdk/crypto/ClientKeyManager.h"
#include "kf/sdk/crypto/OpensslRsaEncryptor.h"
#include "tests/support/FakeHttpClient.hpp"

#include <iostream>
#include <string>

namespace {

    int failures = 0;

    void check(bool condition, const std::string& what) {
        if (!condition) {
            std::cerr << "[FAIL] " << what << "\n";
            ++failures;
        } else {
            std::cout << "[ok] " << what << "\n";
        }
    }

    constexpr const char* PUBLIC_KEY_PEM = R"(-----BEGIN PUBLIC KEY-----
MIIBIjANBgkqhkiG9w0BAQEFAAOCAQ8AMIIBCgKCAQEAtest
-----END PUBLIC KEY-----
)";

} // namespace

void test_public_key_is_fetched_once() {
    kf::test::FakeHttpClient http;
    http.responder = [](const std::string&, const std::string&, const std::string&) {
        return kf::http::HttpResponse{200, R"({"result":"not a real key"})"};
    };

    kf::AuthClient client(kf::Config{}, std::make_shared<kf::test::FakeHttpClient>(http));
    // The key is not a real PEM, so the load fails - but the request was made.
    const auto result = client.login("bot", "secret");
    check(!result.has_value(), "a broken key fails the login");
    check(http.calls.size() == 1, "the public key was fetched once");
    check(http.calls[0].url == "http://localhost:5000/api/auth/public-key", "the key URL");
    check(http.calls[0].method == "GET", "the key is fetched with GET");
}

void test_create_challenger_posts_the_sealed_envelope() {
    kf::test::FakeHttpClient http;
    http.responder = [](const std::string& method, const std::string& url,
                        const std::string& body) {
        if (url.ends_with("/auth/public-key")) {
            return kf::http::HttpResponse{200, R"({"result":")"};
        }
        // The create endpoint answers with the id of the new challenger.
        return kf::http::HttpResponse{200, R"({"result":"42"})"};
    };

    kf::AuthClient client(kf::Config{}, std::make_shared<kf::test::FakeHttpClient>(http));
    const auto id = client.createChallenger("bot", "secret");
    // The public key of the fake is broken, so the call fails - but the shape
    // of the request is what this test is about.
    check(!id.has_value(), "a broken key fails the creation");
    check(http.calls.size() == 2, "the key and the envelope were sent");
    check(http.calls[1].method == "POST", "the envelope is posted");
    check(http.calls[1].url == "http://localhost:5000/api/challenger", "the challenger URL");
    check(http.calls[1].body.contains("RSA-OAEP-SHA256"), "the envelope names the algorithm");
    check(http.calls[1].body.contains("OpenPayload"), "the envelope carries the client's public key");
    check(!http.calls[1].body.contains("secret"), "the secret is not in the clear");
}

void test_login_reports_the_status() {
    kf::test::FakeHttpClient http;
    http.responder = [](const std::string&, const std::string&, const std::string&) {
        return kf::http::HttpResponse{403, R"({"result":"denied"})"};
    };

    kf::AuthClient client(kf::Config{}, std::make_shared<kf::test::FakeHttpClient>(http));
    const auto result = client.login("bot", "secret");
    check(!result.has_value(), "a 403 fails the login");
    check(result.error().httpStatus == 403, "the status is reported");
    check(result.error().code == kf::ErrorCode::Unauthorised, "the code is Unauthorised");
}

int main() {
    test_public_key_is_fetched_once();
    test_create_challenger_posts_the_sealed_envelope();
    test_login_reports_the_status();

    if (failures > 0) {
        std::cerr << failures << " check(s) failed.\n";
        return 1;
    }
    std::cout << "All checks passed.\n";
    return 0;
}
```

- [ ] **Step 3: Run the test to verify it fails**

Run: `cmake --build kf.sdk/build --parallel`

Expected: FAIL — `kf/sdk/AuthClient.hpp` does not exist.

- [ ] **Step 4: Write the header**

Create `kf.sdk/include/kf/sdk/AuthClient.hpp`:

```cpp
// The auth handshake: the server's public key, the sealed envelope and the
// session that answers it.
//
// The SDK never prints anything: the token, the seed and the decrypted
// payload stay inside the objects.

#ifndef KF_SDK_AUTHCLIENT_HPP
#define KF_SDK_AUTHCLIENT_HPP

#include "kf/sdk/Config.hpp"
#include "kf/sdk/Error.hpp"
#include "kf/sdk/Models.hpp"

#include <memory>
#include <optional>
#include <string>

namespace kf {

    namespace crypto {
        class ClientKeyManager;
        class OpensslRsaEncryptor;
    }

    namespace http {
        class IHttpClient;
    }

    class AuthClient {
    public:
        AuthClient(Config config, std::shared_ptr<http::IHttpClient> http);

        /// Registers a challenger. Returns the id the server gave it.
        Result<std::string> createChallenger(const std::string& name, const std::string& secret);

        /// The full handshake. Returns the bearer token and the OTP seed.
        Result<AuthSession> login(const std::string& name, const std::string& secret);

    private:
        /// Fetches the server's public key once and keeps it for the session.
        Result<void> ensureServerKey();

        /// The encrypted body both the create and the login post.
        Result<std::string> sealedEnvelope(const std::string& name, const std::string& secret);

        Config _config;
        std::shared_ptr<http::IHttpClient> _http;
        std::shared_ptr<crypto::OpensslRsaEncryptor> _serverEncryptor;
        std::unique_ptr<crypto::ClientKeyManager> _clientKeyManager;
        bool _serverKeyLoaded{false};
    };

} // namespace kf

#endif // KF_SDK_AUTHCLIENT_HPP
```

- [ ] **Step 5: Write the source**

Create `kf.sdk/src/AuthClient.cpp`:

```cpp
#include "kf/sdk/AuthClient.hpp"

#include "kf/sdk/crypto/Base64.h"
#include "kf/sdk/crypto/ClientKeyManager.h"
#include "kf/sdk/crypto/OpensslRsaEncryptor.h"
#include "kf/sdk/http/IHttpClient.hpp"

#include <format>
#include <nlohmann/json.hpp>
#include <span>

namespace kf {

    namespace {
        constexpr std::string_view jwtPrefix = "JWT:";
        constexpr std::string_view otpSeparator = "__OTP:";

        /// The decrypted answer carries the token and the seed in one string.
        auto splitLoginPayload(const std::string& payload) -> Result<AuthSession> {
            if (!payload.starts_with(jwtPrefix)) {
                return std::unexpected(makeError(ErrorCode::Protocol,
                                                 "The login payload does not start with JWT:"));
            }

            const auto otpPos = payload.find(otpSeparator);
            if (otpPos == std::string::npos) {
                return std::unexpected(makeError(ErrorCode::Protocol,
                                                 "The login payload does not contain __OTP:"));
            }

            auto jwt = payload.substr(jwtPrefix.size(), otpPos - jwtPrefix.size());
            auto seed = payload.substr(otpPos + otpSeparator.size());

            if (jwt.empty()) {
                return std::unexpected(makeError(ErrorCode::Protocol, "The JWT part is empty"));
            }
            if (seed.empty()) {
                return std::unexpected(makeError(ErrorCode::Protocol, "The OTP part is empty"));
            }

            return AuthSession{.jwt = std::move(jwt), .otpSeed = std::move(seed)};
        }
    } // namespace

    AuthClient::AuthClient(Config config, std::shared_ptr<http::IHttpClient> http)
        : _config(std::move(config)),
          _http(std::move(http)),
          _serverEncryptor(std::make_shared<crypto::OpensslRsaEncryptor>()),
          _clientKeyManager(std::make_unique<crypto::ClientKeyManager>())
    {
    }

    auto AuthClient::ensureServerKey() -> Result<void> {
        if (_serverKeyLoaded) {
            return {};
        }

        const auto response = _http->get(_config.publicKeyUrl);
        if (!response) {
            return std::unexpected(response.error());
        }
        if (response->status < 200 || response->status >= 300) {
            return std::unexpected(makeError(errorCodeForStatus(response->status),
                                             std::format("Cannot read the public key (HTTP {}).",
                                                         response->status),
                                             response->status));
        }

        const auto parsed = nlohmann::json::parse(response->body, nullptr, false);
        if (parsed.is_discarded() || !parsed.contains("result") || !parsed["result"].is_string()) {
            return std::unexpected(makeError(ErrorCode::Protocol,
                                             "The public key response has no 'result' field"));
        }

        if (const auto loaded = _serverEncryptor->loadPublicKeyPem(parsed["result"].get<std::string>());
            !loaded) {
            return std::unexpected(makeError(ErrorCode::Crypto, loaded.error()));
        }

        _serverKeyLoaded = true;
        return {};
    }

    auto AuthClient::sealedEnvelope(const std::string& name, const std::string& secret)
        -> Result<std::string>
    {
        if (const auto key = ensureServerKey(); !key) {
            return std::unexpected(key.error());
        }

        if (const auto generated = _clientKeyManager->generate(); !generated) {
            return std::unexpected(makeError(ErrorCode::Crypto, generated.error()));
        }

        // The inner request is plain JSON with the PascalCase property names
        // the API deserializes it with.
        const nlohmann::json inner{
            {"ChallengerName", name},
            {"Secret", secret}
        };
        const auto innerJson = inner.dump();

        const auto encrypted = _serverEncryptor->encrypt(
            std::as_bytes(std::span{innerJson.data(), innerJson.size()}));
        if (!encrypted) {
            return std::unexpected(makeError(ErrorCode::Crypto, encrypted.error()));
        }

        nlohmann::json envelope;
        envelope["Algorithm"] = "RSA-OAEP-SHA256";
        envelope["Version"] = "1.0";
        envelope["Payload"] = crypto::base64Encode(
            std::as_bytes(std::span{encrypted->data(), encrypted->size()}));
        envelope["OpenPayload"] = _clientKeyManager->getPublicKeyPem();

        return envelope.dump();
    }

    auto AuthClient::createChallenger(const std::string& name, const std::string& secret)
        -> Result<std::string>
    {
        const auto envelope = sealedEnvelope(name, secret);
        if (!envelope) {
            return std::unexpected(envelope.error());
        }

        const auto response = _http->post(_config.challengerUrl, *envelope, "application/json");
        if (!response) {
            return std::unexpected(response.error());
        }
        if (response->status < 200 || response->status >= 300) {
            return std::unexpected(makeError(errorCodeForStatus(response->status),
                                             std::format("Cannot create the challenger (HTTP {}).",
                                                         response->status),
                                             response->status));
        }

        const auto parsed = nlohmann::json::parse(response->body, nullptr, false);
        if (parsed.is_discarded() || !parsed.contains("result")) {
            return std::unexpected(makeError(ErrorCode::Protocol,
                                             "The challenger response has no 'result' field"));
        }
        return parsed["result"].dump();
    }

    auto AuthClient::login(const std::string& name, const std::string& secret) -> Result<AuthSession> {
        const auto envelope = sealedEnvelope(name, secret);
        if (!envelope) {
            return std::unexpected(envelope.error());
        }

        const auto response = _http->post(_config.loginUrl, *envelope, "application/json");
        if (!response) {
            return std::unexpected(response.error());
        }
        if (response->status < 200 || response->status >= 300) {
            return std::unexpected(makeError(errorCodeForStatus(response->status),
                                             std::format("Authentication failed (HTTP {}).",
                                                         response->status),
                                             response->status));
        }

        const auto parsed = nlohmann::json::parse(response->body, nullptr, false);
        if (parsed.is_discarded()) {
            return std::unexpected(makeError(ErrorCode::Protocol,
                                             "The login response is not valid JSON"));
        }

        const auto& result = parsed["resultValue"];
        if (!result.contains("encryptedKey") || !result.contains("nonce") ||
            !result.contains("ciphertext") || !result.contains("tag")) {
            return std::unexpected(makeError(ErrorCode::Protocol,
                                             "The login response is missing its fields"));
        }

        const auto encryptedKey = crypto::base64Decode(result["encryptedKey"].get<std::string>());
        const auto nonce = crypto::base64Decode(result["nonce"].get<std::string>());
        const auto ciphertext = crypto::base64Decode(result["ciphertext"].get<std::string>());
        const auto tag = crypto::base64Decode(result["tag"].get<std::string>());
        if (!encryptedKey || !nonce || !ciphertext || !tag) {
            return std::unexpected(makeError(ErrorCode::Crypto,
                                             "Cannot decode the base64 fields of the login response"));
        }

        const auto aesKey = _clientKeyManager->decrypt(*encryptedKey);
        if (!aesKey) {
            return std::unexpected(makeError(ErrorCode::Crypto, aesKey.error()));
        }

        const auto plaintext = crypto::AesGcmDecryptor::decrypt(
            std::as_bytes(std::span{aesKey->data(), aesKey->size()}),
            std::as_bytes(std::span{nonce->data(), nonce->size()}),
            std::as_bytes(std::span{ciphertext->data(), ciphertext->size()}),
            std::as_bytes(std::span{tag->data(), tag->size()}));
        if (!plaintext) {
            return std::unexpected(makeError(ErrorCode::Crypto, plaintext.error()));
        }

        auto session = splitLoginPayload(*plaintext);
        if (!session) {
            return std::unexpected(session.error());
        }

        // The session carries the challenger's name: the UDP packet carries the
        // name, not the token.
        session->name = name;
        return session;
    }

} // namespace kf
```

- [ ] **Step 6: Register the source and the test in CMake**

Add `src/AuthClient.cpp` to `add_library(kf_sdk …)` and add:

```cmake
    add_executable(test_auth tests/test_auth.cpp)
    target_link_libraries(test_auth PRIVATE kf_sdk)
    target_include_directories(test_auth PRIVATE "${CMAKE_CURRENT_SOURCE_DIR}")
    if(MSVC)
        target_compile_options(test_auth PRIVATE /W4 /utf-8)
    else()
        target_compile_options(test_auth PRIVATE -Wall -Wextra -Wpedantic)
    endif()
```

The `target_include_directories` line lets the test include `tests/support/FakeHttpClient.hpp` by its path from the project root.

- [ ] **Step 7: Build and run the test**

Run:

```bash
cmake --build kf.sdk/build --parallel
./kf.sdk/build/test_auth
```

Expected: PASS.

- [ ] **Step 8: Commit**

```bash
git add kf.sdk
git commit -m "feat(kf.sdk): add the auth client - the sealed envelope and the session"
```

---

### Task 8: The lobby client

**Files:**
- Create: `kf.sdk/include/kf/sdk/LobbyClient.hpp`
- Create: `kf.sdk/src/LobbyClient.cpp`
- Create: `kf.sdk/tests/test_lobby.cpp`
- Modify: `kf.sdk/CMakeLists.txt`

**Interfaces:**
- Consumes: `kf::Config`, `kf::http::IHttpClient`, `kf::AuthSession`, `kf::LobbyJoin`, `kf::LobbyStatus`.
- Produces: `kf::LobbyClient::join(session) -> Result<LobbyJoin>`, `kf::LobbyClient::status() -> Result<LobbyStatus>`.

- [ ] **Step 1: Write the failing test**

Create `kf.sdk/tests/test_lobby.cpp`:

```cpp
// The lobby: the long poll that waits for an opponent, and the status it
// reports. The answers come from a fake HTTP client, so no server and no
// waiting is needed.

#include "kf/sdk/LobbyClient.hpp"
#include "tests/support/FakeHttpClient.hpp"

#include <iostream>
#include <string>

namespace {

    int failures = 0;

    void check(bool condition, const std::string& what) {
        if (!condition) {
            std::cerr << "[FAIL] " << what << "\n";
            ++failures;
        } else {
            std::cout << "[ok] " << what << "\n";
        }
    }

    const kf::AuthSession SESSION{.jwt = "token", .otpSeed = "seed"};

} // namespace

void test_join_posts_the_ready_request() {
    kf::test::FakeHttpClient http;
    http.responder = [](const std::string&, const std::string&, const std::string&) {
        return kf::http::HttpResponse{
            200,
            R"({"success":true,"message":"Match 1 started: bot vs foe.","matchId":"1","opponent":"foe"})"};
    };

    kf::LobbyClient client(kf::Config{}, std::make_shared<kf::test::FakeHttpClient>(http));
    const auto joined = client.join(SESSION);

    check(joined.has_value(), "the join succeeds");
    check(joined->matchId == "1", "the match id");
    check(joined->opponent == "foe", "the opponent");
    check(http.calls.size() == 1, "one request");
    check(http.calls[0].method == "POST", "the ready request is a POST");
    check(http.calls[0].url == "http://localhost:5000/api/lobby", "the lobby URL");
    check(http.calls[0].body.contains("\"isReady\":true"), "the request asks to be ready");
}

void test_join_maps_the_statuses() {
    const auto joinWith = [](int status, const std::string& body) {
        kf::test::FakeHttpClient http;
        http.responder = [status, body](const std::string&, const std::string&, const std::string&) {
            return kf::http::HttpResponse{status, body};
        };
        kf::LobbyClient client(kf::Config{}, std::make_shared<kf::test::FakeHttpClient>(http));
        return client.join(SESSION);
    };

    const auto timeout = joinWith(408, R"({"success":false,"message":"No opponent."})");
    check(!timeout.has_value(), "a 408 fails the join");
    check(timeout.error().code == kf::ErrorCode::Timeout, "a 408 is a timeout");

    const auto conflict = joinWith(409, R"({"success":false,"message":"You are already in match 1."})");
    check(!conflict.has_value(), "a 409 fails the join");
    check(conflict.error().code == kf::ErrorCode::Conflict, "a 409 is a conflict");

    const auto forbidden = joinWith(403, R"({"success":false,"message":"The token does not match."})");
    check(!forbidden.has_value(), "a 403 fails the join");
    check(forbidden.error().code == kf::ErrorCode::Unauthorised, "a 403 is unauthorised");
}

void test_status_reads_the_queue() {
    kf::test::FakeHttpClient http;
    http.responder = [](const std::string&, const std::string&, const std::string&) {
        return kf::http::HttpResponse{
            200,
            R"({"waitingCount":2,"queue":["bot","foe"],"players":[{"name":"bot","isReady":true,"status":"Ready","lastActive":"2026-11-27T10:00:00Z","readySince":"2026-11-27T10:00:00Z","avatarUrl":"/api/challenger/1/avatar","matchId":null,"opponent":null}]})"};
    };

    kf::LobbyClient client(kf::Config{}, std::make_shared<kf::test::FakeHttpClient>(http));
    const auto status = client.status();

    check(status.has_value(), "the status is read");
    check(status->waitingCount == 2, "the waiting count");
    check(status->queue.size() == 2, "the queue");
    check(status->queue[0] == "bot", "the first of the queue");
    check(status->players.size() == 1, "the players");
    check(status->players[0].name == "bot", "the name of the player");
    check(status->players[0].isReady, "the player is ready");
    check(http.calls[0].url == "http://localhost:5000/api/lobby/status", "the status URL");
}

int main() {
    test_join_posts_the_ready_request();
    test_join_maps_the_statuses();
    test_status_reads_the_queue();

    if (failures > 0) {
        std::cerr << failures << " check(s) failed.\n";
        return 1;
    }
    std::cout << "All checks passed.\n";
    return 0;
}
```

- [ ] **Step 2: Run the test to verify it fails**

Run: `cmake --build kf.sdk/build --parallel`

Expected: FAIL — `kf/sdk/LobbyClient.hpp` does not exist.

- [ ] **Step 3: Write the header**

Create `kf.sdk/include/kf/sdk/LobbyClient.hpp`:

```cpp
// The lobby: the long poll that waits for an opponent, and the status of the
// queue.

#ifndef KF_SDK_LOBBYCLIENT_HPP
#define KF_SDK_LOBBYCLIENT_HPP

#include "kf/sdk/Config.hpp"
#include "kf/sdk/Error.hpp"
#include "kf/sdk/Models.hpp"

#include <memory>
#include <string>

namespace kf {

    namespace http {
        class IHttpClient;
    }

    class LobbyClient {
    public:
        LobbyClient(Config config, std::shared_ptr<http::IHttpClient> http);

        /// Marks the challenger ready and waits for an opponent. The server
        /// holds the request for up to 60 seconds; when nobody opposed in time
        /// it answers with a timeout and the challenger stays in the queue.
        ///
        /// The caller is the token, not the body: the body may only repeat the
        /// challenger's own name.
        Result<LobbyJoin> join(const AuthSession& session);

        /// The challengers waiting in the lobby.
        Result<LobbyStatus> status();

    private:
        Config _config;
        std::shared_ptr<http::IHttpClient> _http;
    };

} // namespace kf

#endif // KF_SDK_LOBBYCLIENT_HPP
```

- [ ] **Step 4: Write the source**

Create `kf.sdk/src/LobbyClient.cpp`:

```cpp
#include "kf/sdk/LobbyClient.hpp"

#include "kf/sdk/http/IHttpClient.hpp"

#include <format>
#include <nlohmann/json.hpp>

namespace kf {

    LobbyClient::LobbyClient(Config config, std::shared_ptr<http::IHttpClient> http)
        : _config(std::move(config)), _http(std::move(http))
    {
    }

    auto LobbyClient::join(const AuthSession& session) -> Result<LobbyJoin> {
        // The API deserializes the body with camelCase property names.
        const nlohmann::json body{
            {"isReady", true}
        };

        const auto response = _http->post(_config.lobbyUrl, body.dump(), "application/json");
        if (!response) {
            return std::unexpected(response.error());
        }

        const auto parsed = nlohmann::json::parse(response->body, nullptr, false);
        const std::string message = parsed.is_discarded()
            ? std::format("The lobby answered with HTTP {} and no JSON.", response->status)
            : parsed.value("message", std::string{});

        if (response->status < 200 || response->status >= 300) {
            return std::unexpected(makeError(errorCodeForStatus(response->status),
                                             message.empty()
                                                 ? std::format("The lobby answered with HTTP {}.",
                                                               response->status)
                                                 : message,
                                             response->status));
        }

        LobbyJoin joined;
        joined.success = parsed.value("success", false);
        joined.message = message;
        joined.matchId = parsed.value("matchId", std::string{});
        joined.opponent = parsed.value("opponent", std::string{});
        return joined;
    }

    auto LobbyClient::status() -> Result<LobbyStatus> {
        const auto response = _http->get(_config.lobbyStatusUrl);
        if (!response) {
            return std::unexpected(response.error());
        }
        if (response->status < 200 || response->status >= 300) {
            return std::unexpected(makeError(errorCodeForStatus(response->status),
                                             std::format("Cannot read the lobby (HTTP {}).",
                                                         response->status),
                                             response->status));
        }

        const auto parsed = nlohmann::json::parse(response->body, nullptr, false);
        if (parsed.is_discarded()) {
            return std::unexpected(makeError(ErrorCode::Protocol,
                                             "The lobby status is not valid JSON"));
        }

        LobbyStatus status;
        status.waitingCount = parsed.value("waitingCount", 0);
        if (parsed.contains("queue") && parsed["queue"].is_array()) {
            status.queue = parsed["queue"].get<std::vector<std::string>>();
        }
        if (parsed.contains("players") && parsed["players"].is_array()) {
            for (const auto& player : parsed["players"]) {
                LobbyPlayer entry;
                entry.name = player.value("name", std::string{});
                entry.isReady = player.value("isReady", false);
                entry.status = player.value("status", std::string{});
                entry.lastActive = player.value("lastActive", std::string{});
                entry.readySince = player.value("readySince", std::string{});
                entry.avatarUrl = player.value("avatarUrl", std::string{});
                entry.matchId = player.value("matchId", std::string{});
                entry.opponent = player.value("opponent", std::string{});
                status.players.push_back(std::move(entry));
            }
        }
        return status;
    }

} // namespace kf
```

The bearer token travels in the `Authorization` header. `IHttpClient::post` carries it
(Task 5 gave both `get` and `post` the parameter), so the lobby client passes it:

```cpp
        const auto response = _http->post(_config.lobbyUrl, body.dump(), "application/json",
                                          session.jwt);
```

`FakeHttpClient` records the token in `Call::bearerToken`.

- [ ] **Step 5: Register the source and the test in CMake**

Add `src/LobbyClient.cpp` to `add_library(kf_sdk …)` and add:

```cmake
    add_executable(test_lobby tests/test_lobby.cpp)
    target_link_libraries(test_lobby PRIVATE kf_sdk)
    target_include_directories(test_lobby PRIVATE "${CMAKE_CURRENT_SOURCE_DIR}")
    if(MSVC)
        target_compile_options(test_lobby PRIVATE /W4 /utf-8)
    else()
        target_compile_options(test_lobby PRIVATE -Wall -Wextra -Wpedantic)
    endif()
```

- [ ] **Step 6: Build and run the test**

Run:

```bash
cmake --build kf.sdk/build --parallel
./kf.sdk/build/test_lobby
```

Expected: PASS.

- [ ] **Step 7: Commit**

```bash
git add kf.sdk
git commit -m "feat(kf.sdk): add the lobby client - the long poll and the queue status"
```

---

### Task 9: The match client and the match stream

**Files:**
- Create: `kf.sdk/include/kf/sdk/MatchStream.hpp`
- Create: `kf.sdk/src/MatchStream.cpp`
- Create: `kf.sdk/include/kf/sdk/MatchClient.hpp`
- Create: `kf.sdk/src/MatchClient.cpp`
- Create: `kf.sdk/tests/support/FakeEventStream.hpp`
- Create: `kf.sdk/tests/test_match.cpp`
- Create: `kf.sdk/tests/test_stream.cpp`
- Modify: `kf.sdk/CMakeLists.txt`

**Interfaces:**
- Consumes: `kf::Config`, `kf::http::IHttpClient`, `kf::http::IEventStream`, `kf::MatchState`, `kf::MatchEventFrame`.
- Produces: `kf::MatchStream` (`poll`, `onFrame`, `close`), `kf::MatchClient::getState(matchId)`, `kf::MatchClient::openStream(matchId)`.

- [ ] **Step 1: Write the test support**

Create `kf.sdk/tests/support/FakeEventStream.hpp`:

```cpp
// The event stream the tests use instead of the network. A test pushes the
// frames it wants and the stream ends when the test says so.

#ifndef KF_SDK_TESTS_FAKEEVENTSTREAM_HPP
#define KF_SDK_TESTS_FAKEEVENTSTREAM_HPP

#include "kf/sdk/http/IEventStream.hpp"

#include <atomic>
#include <mutex>
#include <string>
#include <utility>
#include <vector>

namespace kf::test {

    class FakeEventStream final : public http::IEventStream {
    public:
        /// The frames the stream hands over when it runs.
        std::vector<std::string> frames;
        /// What the stream reports when it ends. 200 means it ran to the end.
        int status{200};
        /// The transport error the stream reports, if any.
        std::string transportError;

        /// The handler of the run that is in flight, so a test can push a frame.
        std::mutex mutex;
        std::atomic<bool> running{false};
        std::function<void(std::string_view)> handler;

        [[nodiscard]] auto run(const FrameHandler& onFrame) -> SseOutcome override {
            {
                std::lock_guard lock(mutex);
                handler = onFrame;
                running = true;
            }

            for (const auto& frame : frames) {
                onFrame(frame);
            }

            if (!transportError.empty()) {
                return std::unexpected(transportError);
            }
            return status;
        }
    };

} // namespace kf::test

#endif // KF_SDK_TESTS_FAKEEVENTSTREAM_HPP
```

- [ ] **Step 2: Write the failing stream test**

Create `kf.sdk/tests/test_stream.cpp`:

```cpp
// The match stream: the frames that arrive, the poll that waits for them,
// the callback that receives them and the end of the stream.

#include "kf/sdk/MatchStream.hpp"
#include "tests/support/FakeEventStream.hpp"

#include <atomic>
#include <chrono>
#include <iostream>
#include <string>
#include <thread>

namespace {

    int failures = 0;

    void check(bool condition, const std::string& what) {
        if (!condition) {
            std::cerr << "[FAIL] " << what << "\n";
            ++failures;
        } else {
            std::cout << "[ok] " << what << "\n";
        }
    }

    const char* FRAME = R"({"matchId":"1","kind":"turn","turnNumber":7,"events":[],"state":{
        "matchId":"1","status":"InProgress","winner":"","turnNumber":7,
        "boundsMin":{"x":0,"y":0},"boundsMax":{"x":19,"y":19},
        "fighter1":{"id":"a","name":"bot","position":{"x":1,"y":2},"direction":"North",
                    "hitPoints":3,"maxHitPoints":3,"isAlive":true,"isShieldActive":false,
                    "mainWeapon":"Sword","offhandItem":"Shield","activeBonuses":[],
                    "bufferedMovesCount":0},
        "fighter2":{"id":"b","name":"foe","position":{"x":5,"y":6},"direction":"South",
                    "hitPoints":3,"maxHitPoints":3,"isAlive":true,"isShieldActive":false,
                    "mainWeapon":"Spear","offhandItem":"Hammer","activeBonuses":["Horse"],
                    "bufferedMovesCount":0},
        "bonuses":[]}})";

} // namespace

void test_poll_returns_the_frame() {
    auto stream = std::make_shared<kf::test::FakeEventStream>();
    stream->frames = {FRAME};

    kf::MatchStream matchStream("http://localhost:5000/api/match/1/stream",
                                [stream](const std::string&) {
                                    return std::unique_ptr<kf::http::IEventStream>(stream);
                                });

    const auto frame = matchStream.poll(std::chrono::milliseconds(500));
    check(frame.has_value(), "the poll succeeds");
    check(frame->has_value(), "a frame arrived");
    check((*frame)->turnNumber == 7, "the turn number");
    check((*frame)->state.fighter1.name == "bot", "the fighter");
    check((*frame)->state.fighter2.activeBonuses.size() == 1, "the bonuses");
}

void test_poll_times_out() {
    auto stream = std::make_shared<kf::test::FakeEventStream>();
    stream->frames = {};

    kf::MatchStream matchStream("http://localhost:5000/api/match/1/stream",
                                [stream](const std::string&) {
                                    return std::unique_ptr<kf::http::IEventStream>(stream);
                                });

    const auto frame = matchStream.poll(std::chrono::milliseconds(50));
    check(frame.has_value(), "the poll succeeds");
    check(!frame->has_value(), "no frame arrived");
}

void test_the_callback_receives_the_frames() {
    auto stream = std::make_shared<kf::test::FakeEventStream>();
    stream->frames = {FRAME};

    kf::MatchStream matchStream("http://localhost:5000/api/match/1/stream",
                                [stream](const std::string&) {
                                    return std::unique_ptr<kf::http::IEventStream>(stream);
                                });

    std::atomic<int> received{0};
    matchStream.onFrame([&received](const kf::MatchEventFrame&) { received++; });

    // The callback runs on the stream's own thread, so the wait is a wait.
    for (int i = 0; i < 100 && received == 0; ++i) {
        std::this_thread::sleep_for(std::chrono::milliseconds(10));
    }
    check(received.load() == 1, "the callback received the frame");
}

void test_the_stream_reports_its_end() {
    auto stream = std::make_shared<kf::test::FakeEventStream>();
    stream->frames = {FRAME};
    stream->transportError = "the connection was reset";

    kf::MatchStream matchStream("http://localhost:5000/api/match/1/stream",
                                [stream](const std::string&) {
                                    return std::unique_ptr<kf::http::IEventStream>(stream);
                                });

    const auto frame = matchStream.poll(std::chrono::milliseconds(500));
    check(frame.has_value(), "the first frame arrives");
    check(frame->has_value(), "the first frame is there");

    // The next poll finds the stream ended.
    kf::Error error;
    for (int i = 0; i < 100; ++i) {
        const auto next = matchStream.poll(std::chrono::milliseconds(50));
        if (!next) {
            error = next.error();
            break;
        }
    }
    check(error.code == kf::ErrorCode::Transport, "the end of the stream is an error");
    check(error.message.find("the connection was reset") != std::string::npos,
          "the message carries the reason");
}

int main() {
    test_poll_returns_the_frame();
    test_poll_times_out();
    test_the_callback_receives_the_frames();
    test_the_stream_reports_its_end();

    if (failures > 0) {
        std::cerr << failures << " check(s) failed.\n";
        return 1;
    }
    std::cout << "All checks passed.\n";
    return 0;
}
```

- [ ] **Step 3: Run the test to verify it fails**

Run: `cmake --build kf.sdk/build --parallel`

Expected: FAIL — `kf/sdk/MatchStream.hpp` does not exist.

- [ ] **Step 4: Write the stream header**

Create `kf.sdk/include/kf/sdk/MatchStream.hpp`:

```cpp
// The stream of a match: the frames the API publishes, as they arrive.
//
// Two ways to consume it, one implementation. A worker thread reads the
// Server-Sent Events connection and pushes the parsed frames into a bounded
// queue; the poll drains the queue, the callback is called on the worker's
// thread.

#ifndef KF_SDK_MATCHSTREAM_HPP
#define KF_SDK_MATCHSTREAM_HPP

#include "kf/sdk/Error.hpp"
#include "kf/sdk/Models.hpp"

#include <chrono>
#include <condition_variable>
#include <deque>
#include <functional>
#include <memory>
#include <mutex>
#include <optional>
#include <string>
#include <thread>
#include <vector>

namespace kf {

    namespace http {
        class IEventStream;
    }

    class MatchStream {
    public:
        /// Builds the event stream of a URL. The factory is the seam: the
        /// default one talks to the network, a test pushes its own frames.
        using EventStreamFactory =
            std::function<std::unique_ptr<http::IEventStream>(const std::string& url)>;

        /// The frames the stream hands over.
        using FrameHandler = std::function<void(const MatchEventFrame&)>;

        /// How many frames the queue holds before the oldest ones are dropped.
        static constexpr std::size_t QueueCapacity = 256;

        MatchStream(std::string url, EventStreamFactory factory);
        ~MatchStream();

        MatchStream(const MatchStream&) = delete;
        MatchStream& operator=(const MatchStream&) = delete;

        /// Waits up to `timeout` for the next frame.
        ///
        /// An empty optional means the wait expired and nothing arrived. An
        /// error means the stream ended: the message says why, the way the
        /// client has always reported it.
        Result<std::optional<MatchEventFrame>> poll(std::chrono::milliseconds timeout);

        /// Registers a handler that receives every frame. It runs on the
        /// stream's own thread and must not block for long. Registering a
        /// handler and polling at the same time is allowed - both drain the
        /// same queue.
        void onFrame(FrameHandler handler);

        /// Stops the stream and joins its thread. The destructor does it too.
        void close();

    private:
        void start();
        void stop();
        void push(MatchEventFrame frame);

        std::string _url;
        EventStreamFactory _factory;

        std::mutex _mutex;
        std::condition_variable _ready;
        std::deque<MatchEventFrame> _queue;
        std::vector<FrameHandler> _handlers;
        bool _running{false};
        bool _finished{false};
        std::optional<Error> _error;
        std::thread _worker;
    };

} // namespace kf

#endif // KF_SDK_MATCHSTREAM_HPP
```

- [ ] **Step 5: Write the stream source**

Create `kf.sdk/src/MatchStream.cpp`:

```cpp
#include "kf/sdk/MatchStream.hpp"

#include "kf/sdk/http/CprEventStream.hpp"
#include "kf/sdk/http/IEventStream.hpp"
#include "kf/sdk/http/SseOutcome.hpp"

#include <nlohmann/json.hpp>

namespace kf {

    namespace {
        /// The queue drops the oldest frames when it is full: a bot that stops
        /// consuming must not make the SDK grow without bound.
        auto parseFrame(const std::string& json) -> std::optional<MatchEventFrame> {
            try {
                const auto parsed = nlohmann::json::parse(json);
                MatchEventFrame frame;
                parsed.get_to(frame);
                return frame;
            } catch (const std::exception&) {
                // A frame that does not parse is skipped: it must not kill the
                // stream, and the state is still reachable through the state
                // endpoint.
                return std::nullopt;
            }
        }
    } // namespace

    MatchStream::MatchStream(std::string url, EventStreamFactory factory)
        : _url(std::move(url)), _factory(std::move(factory))
    {
        if (!_factory) {
            _factory = [](const std::string& url) {
                return std::make_unique<http::CprEventStream>(url);
            };
        }
        start();
    }

    MatchStream::~MatchStream() {
        stop();
    }

    void MatchStream::start() {
        {
            std::lock_guard lock(_mutex);
            _running = true;
        }

        _worker = std::thread([this] {
            auto stream = _factory(_url);
            if (!stream) {
                std::lock_guard lock(_mutex);
                _error = makeError(ErrorCode::Transport, "The event stream could not be created.");
                _finished = true;
                _running = false;
                _ready.notify_all();
                return;
            }

            const auto outcome = stream->run([this](std::string_view frame) {
                if (const auto parsed = parseFrame(std::string{frame})) {
                    push(*parsed);
                }
            });

            {
                std::lock_guard lock(_mutex);
                if (!outcome) {
                    _error = makeError(ErrorCode::Transport, *outcome);
                } else if (*outcome != 200) {
                    _error = makeError(errorCodeForStatus(*outcome),
                                       http::describeStreamOutcome(outcome));
                }
                _finished = true;
                _running = false;
            }
            _ready.notify_all();
        });
    }

    void MatchStream::stop() {
        {
            std::lock_guard lock(_mutex);
            if (!_running) {
                return;
            }
            _running = false;
        }
        _ready.notify_all();
        if (_worker.joinable()) {
            _worker.join();
        }
    }

    void MatchStream::push(MatchEventFrame frame) {
        std::vector<FrameHandler> handlers;
        {
            std::lock_guard lock(_mutex);
            if (_queue.size() >= QueueCapacity) {
                _queue.pop_front();
            }
            _queue.push_back(frame);
            handlers = _handlers;
        }
        _ready.notify_all();

        for (const auto& handler : handlers) {
            handler(frame);
        }
    }

    auto MatchStream::poll(std::chrono::milliseconds timeout) -> Result<std::optional<MatchEventFrame>> {
        std::unique_lock lock(_mutex);
        _ready.wait_for(lock, timeout, [this] { return !_queue.empty() || _finished; });

        if (!_queue.empty()) {
            auto frame = std::move(_queue.front());
            _queue.pop_front();
            return std::optional<MatchEventFrame>{std::move(frame)};
        }

        if (_error) {
            return std::unexpected(*_error);
        }

        return std::optional<MatchEventFrame>{std::nullopt};
    }

    void MatchStream::onFrame(FrameHandler handler) {
        {
            std::lock_guard lock(_mutex);
            _handlers.push_back(std::move(handler));
        }
    }

    void MatchStream::close() {
        stop();
    }

} // namespace kf
```

- [ ] **Step 6: Write the match client header and source**

Create `kf.sdk/include/kf/sdk/MatchClient.hpp`:

```cpp
// The match: its state, and the stream of its turns.

#ifndef KF_SDK_MATCHCLIENT_HPP
#define KF_SDK_MATCHCLIENT_HPP

#include "kf/sdk/Config.hpp"
#include "kf/sdk/Error.hpp"
#include "kf/sdk/MatchStream.hpp"
#include "kf/sdk/Models.hpp"

#include <memory>
#include <string>

namespace kf {

    namespace http {
        class IHttpClient;
    }

    class MatchClient {
    public:
        MatchClient(Config config, std::shared_ptr<http::IHttpClient> http);

        /// The current state of a match.
        Result<MatchState> getState(const std::string& matchId);

        /// Opens the event stream of a match. The caller owns the stream.
        Result<std::unique_ptr<MatchStream>> openStream(const std::string& matchId,
                                                         MatchStream::EventStreamFactory factory = {});

    private:
        Config _config;
        std::shared_ptr<http::IHttpClient> _http;
    };

} // namespace kf

#endif // KF_SDK_MATCHCLIENT_HPP
```

Create `kf.sdk/src/MatchClient.cpp`:

```cpp
#include "kf/sdk/MatchClient.hpp"

#include "kf/sdk/http/IHttpClient.hpp"

#include <format>
#include <nlohmann/json.hpp>

namespace kf {

    MatchClient::MatchClient(Config config, std::shared_ptr<http::IHttpClient> http)
        : _config(std::move(config)), _http(std::move(http))
    {
    }

    auto MatchClient::getState(const std::string& matchId) -> Result<MatchState> {
        const auto response = _http->get(_config.matchStateUrlFor(matchId));
        if (!response) {
            return std::unexpected(response.error());
        }
        if (response->status < 200 || response->status >= 300) {
            return std::unexpected(makeError(errorCodeForStatus(response->status),
                                             std::format("Cannot read the match state (HTTP {}).",
                                                         response->status),
                                             response->status));
        }

        try {
            const auto parsed = nlohmann::json::parse(response->body);
            MatchState state;
            parsed.get_to(state);
            return state;
        } catch (const std::exception& e) {
            return std::unexpected(makeError(ErrorCode::Protocol,
                                             std::format("The match state is not valid JSON: {}",
                                                         e.what())));
        }
    }

    auto MatchClient::openStream(const std::string& matchId, MatchStream::EventStreamFactory factory)
        -> Result<std::unique_ptr<MatchStream>>
    {
        return std::make_unique<MatchStream>(_config.matchStreamUrlFor(matchId), std::move(factory));
    }

} // namespace kf
```

- [ ] **Step 7: Write the match test**

Create `kf.sdk/tests/test_match.cpp`:

```cpp
// The match client: the state endpoint, the endpoint templates and the
// frames of the stream.

#include "kf/sdk/MatchClient.hpp"
#include "tests/support/FakeHttpClient.hpp"

#include <iostream>
#include <string>

namespace {

    int failures = 0;

    void check(bool condition, const std::string& what) {
        if (!condition) {
            std::cerr << "[FAIL] " << what << "\n";
            ++failures;
        } else {
            std::cout << "[ok] " << what << "\n";
        }
    }

    const char* STATE = R"({
        "matchId": "1", "status": "InProgress", "winner": "", "turnNumber": 3,
        "boundsMin": {"x": 0, "y": 0}, "boundsMax": {"x": 19, "y": 19},
        "fighter1": {"id": "a", "name": "bot", "position": {"x": 1, "y": 2}, "direction": "North",
                     "hitPoints": 3, "maxHitPoints": 3, "isAlive": true, "isShieldActive": false,
                     "mainWeapon": "Sword", "offhandItem": "Shield", "activeBonuses": [],
                     "bufferedMovesCount": 0},
        "fighter2": {"id": "b", "name": "foe", "position": {"x": 5, "y": 6}, "direction": "South",
                     "hitPoints": 2, "maxHitPoints": 3, "isAlive": true, "isShieldActive": true,
                     "mainWeapon": "Spear", "offhandItem": "Hammer", "activeBonuses": ["Horse"],
                     "bufferedMovesCount": 1},
        "bonuses": [{"id": "c", "type": "Heart", "position": {"x": 3, "y": 3},
                     "hitPoints": 1, "isCollected": false, "isDestroyed": false}]
    })";

} // namespace

void test_get_state_reads_the_state() {
    kf::test::FakeHttpClient http;
    http.responder = [](const std::string&, const std::string&, const std::string&) {
        return kf::http::HttpResponse{200, STATE};
    };

    kf::MatchClient client(kf::Config{}, std::make_shared<kf::test::FakeHttpClient>(http));
    const auto state = client.getState("1");

    check(state.has_value(), "the state is read");
    check(state->matchId == "1", "the match id");
    check(state->turnNumber == 3, "the turn number");
    check(state->fighter1.name == "bot", "the first fighter");
    check(state->fighter2.hitPoints == 2, "the hit points");
    check(state->bonuses.size() == 1, "the bonuses");
    check(state->bonuses[0].type == "Heart", "the bonus type");
    check(http.calls[0].url == "http://localhost:5000/api/match/1/state", "the state URL");
}

void test_get_state_reports_a_missing_match() {
    kf::test::FakeHttpClient http;
    http.responder = [](const std::string&, const std::string&, const std::string&) {
        return kf::http::HttpResponse{404, R"({"message":"no such match"})"};
    };

    kf::MatchClient client(kf::Config{}, std::make_shared<kf::test::FakeHttpClient>(http));
    const auto state = client.getState("nope");

    check(!state.has_value(), "a 404 fails");
    check(state.error().code == kf::ErrorCode::NotFound, "a 404 is NotFound");
}

int main() {
    test_get_state_reads_the_state();
    test_get_state_reports_a_missing_match();

    if (failures > 0) {
        std::cerr << failures << " check(s) failed.\n";
        return 1;
    }
    std::cout << "All checks passed.\n";
    return 0;
}
```

- [ ] **Step 8: Register the sources and the tests in CMake**

Add `src/MatchClient.cpp` and `src/MatchStream.cpp` to `add_library(kf_sdk …)` and add:

```cmake
    add_executable(test_match tests/test_match.cpp)
    target_link_libraries(test_match PRIVATE kf_sdk)
    target_include_directories(test_match PRIVATE "${CMAKE_CURRENT_SOURCE_DIR}")
    if(MSVC)
        target_compile_options(test_match PRIVATE /W4 /utf-8)
    else()
        target_compile_options(test_match PRIVATE -Wall -Wextra -Wpedantic)
    endif()

    add_executable(test_stream tests/test_stream.cpp)
    target_link_libraries(test_stream PRIVATE kf_sdk)
    target_include_directories(test_stream PRIVATE "${CMAKE_CURRENT_SOURCE_DIR}")
    if(MSVC)
        target_compile_options(test_stream PRIVATE /W4 /utf-8)
    else()
        target_compile_options(test_stream PRIVATE -Wall -Wextra -Wpedantic)
    endif()
```

- [ ] **Step 9: Build and run the tests**

Run:

```bash
cmake --build kf.sdk/build --parallel
./kf.sdk/build/test_match && ./kf.sdk/build/test_stream
```

Expected: PASS.

- [ ] **Step 10: Commit**

```bash
git add kf.sdk
git commit -m "feat(kf.sdk): add the match client and the match stream"
```

---

### Task 10: The command client

**Files:**
- Create: `kf.sdk/include/kf/sdk/CommandClient.hpp`
- Create: `kf.sdk/src/CommandClient.cpp`
- Create: `kf.sdk/tests/support/FakeUdpClient.hpp`
- Create: `kf.sdk/tests/test_command.cpp`
- Modify: `kf.sdk/CMakeLists.txt`

**Interfaces:**
- Consumes: `kf::Config`, `kf::udp::IUdpClient`, `kf::crypto::OtpService`, `kf::Command`, `kf::UdpPacket`.
- Produces: `kf::CommandClient::createPacket(name, seedOrCode, command, seq)`, `kf::CommandClient::send(packet)`, `kf::CommandClient::sendCommand(name, seedOrCode, command, seq)`.

- [ ] **Step 1: Write the test support**

Create `kf.sdk/tests/support/FakeUdpClient.hpp`:

```cpp
// The UDP client the tests use instead of the network. It records what was
// sent and answers with a fixed size.

#ifndef KF_SDK_TESTS_FAKEUDPCLIENT_HPP
#define KF_SDK_TESTS_FAKEUDPCLIENT_HPP

#include "kf/sdk/udp/IUdpClient.hpp"

#include <string>
#include <vector>

namespace kf::test {

    class FakeUdpClient final : public udp::IUdpClient {
    public:
        struct Sent {
            std::string host;
            int port{};
            std::string message;
        };

        std::vector<Sent> sent;
        /// The size the send reports. Zero means a failure.
        std::size_t reportedSize{0};
        bool fail{false};

        [[nodiscard]] auto send(const std::string& host, int port,
                                std::span<const std::byte> data) -> Result<size_t> override {
            return send(host, port, std::string_view{reinterpret_cast<const char*>(data.data()),
                                                      data.size()});
        }

        [[nodiscard]] auto send(const std::string& host, int port,
                                std::string_view message) -> Result<size_t> override {
            sent.push_back({.host = host, .port = port, .message = std::string{message}});
            if (fail) {
                return std::unexpected(makeError(ErrorCode::Transport, "the socket refused the packet"));
            }
            return reportedSize;
        }
    };

} // namespace kf::test

#endif // KF_SDK_TESTS_FAKEUDPCLIENT_HPP
```

- [ ] **Step 2: Write the failing test**

Create `kf.sdk/tests/test_command.cpp`:

```cpp
// The game commands: the packet they travel in, the TOTP that signs it and
// the grammar the server accepts.

#include "kf/sdk/CommandClient.hpp"
#include "tests/support/FakeUdpClient.hpp"

#include <iostream>
#include <nlohmann/json.hpp>
#include <string>

namespace {

    int failures = 0;

    void check(bool condition, const std::string& what) {
        if (!condition) {
            std::cerr << "[FAIL] " << what << "\n";
            ++failures;
        } else {
            std::cout << "[ok] " << what << "\n";
        }
    }

} // namespace

void test_the_packet_carries_the_command() {
    kf::test::FakeUdpClient udp;
    udp.reportedSize = 128;

    kf::CommandClient client(kf::Config{}, std::make_shared<kf::test::FakeUdpClient>(udp));
    const auto sent = client.sendCommand("bot", "JBSWY3DPEHPK3PXP", kf::Command::HitMain, 42);

    check(sent.has_value(), "the command is sent");
    check(udp.sent.size() == 1, "one packet");
    check(udp.sent[0].host == "127.0.0.1", "the host");
    check(udp.sent[0].port == 5050, "the port");

    const auto parsed = nlohmann::json::parse(udp.sent[0].message);
    check(parsed["n"] == "bot", "the packet names the challenger");
    check(parsed["cmd"] == "hit_main", "the packet carries the command");
    check(parsed["seq"] == 42, "the packet carries the sequence number");
    check(parsed["v"] == 1, "the protocol version");
    check(parsed["otp"].get<std::string>().size() == 6, "the OTP is six digits");
}

void test_a_six_digit_code_is_used_as_it_is() {
    kf::test::FakeUdpClient udp;

    kf::CommandClient client(kf::Config{}, std::make_shared<kf::test::FakeUdpClient>(udp));
    client.sendCommand("bot", "123456", kf::Command::Move);

    const auto parsed = nlohmann::json::parse(udp.sent[0].message);
    check(parsed["otp"] == "123456", "the code is used as it is");
    check(parsed["cmd"] == "move", "the command");
}

void test_the_empty_arguments_are_refused() {
    kf::test::FakeUdpClient udp;

    kf::CommandClient client(kf::Config{}, std::make_shared<kf::test::FakeUdpClient>(udp));

    check(!client.sendCommand("", "seed", kf::Command::Move).has_value(), "an empty name is refused");
    check(!client.sendCommand("bot", "", kf::Command::Move).has_value(), "an empty seed is refused");
    check(udp.sent.empty(), "nothing was sent");
}

int main() {
    test_the_packet_carries_the_command();
    test_a_six_digit_code_is_used_as_it_is();
    test_the_empty_arguments_are_refused();

    if (failures > 0) {
        std::cerr << failures << " check(s) failed.\n";
        return 1;
    }
    std::cout << "All checks passed.\n";
    return 0;
}
```

- [ ] **Step 3: Run the test to verify it fails**

Run: `cmake --build kf.sdk/build --parallel`

Expected: FAIL — `kf/sdk/CommandClient.hpp` does not exist.

- [ ] **Step 4: Write the header**

Create `kf.sdk/include/kf/sdk/CommandClient.hpp`:

```cpp
// The game commands: the packets the UDP protocol carries.

#ifndef KF_SDK_COMMANDCLIENT_HPP
#define KF_SDK_COMMANDCLIENT_HPP

#include "kf/sdk/Config.hpp"
#include "kf/sdk/Enums.hpp"
#include "kf/sdk/Error.hpp"
#include "kf/sdk/UdpPacket.hpp"

#include <cstdint>
#include <memory>
#include <optional>
#include <string>

namespace kf {

    namespace udp {
        class IUdpClient;
    }

    class CommandClient {
    public:
        CommandClient(Config config, std::shared_ptr<udp::IUdpClient> udp);

        /// Builds the packet of one command. The OTP seed may be a Base32 seed
        /// or a six-digit code; a seed is turned into the code of the moment.
        Result<UdpPacket> createPacket(const std::string& challengerName,
                                       const std::string& otpSeedOrCode,
                                       Command command,
                                       uint32_t sequenceNumber = 1,
                                       std::optional<int64_t> timestampMs = std::nullopt);

        /// Sends a prepared packet to the configured host and port.
        Result<size_t> send(const UdpPacket& packet);

        /// Builds and sends one command.
        Result<size_t> sendCommand(const std::string& challengerName,
                                   const std::string& otpSeedOrCode,
                                   Command command,
                                   uint32_t sequenceNumber = 1);

    private:
        Config _config;
        std::shared_ptr<udp::IUdpClient> _udp;
    };

} // namespace kf

#endif // KF_SDK_COMMANDCLIENT_HPP
```

- [ ] **Step 5: Write the source**

Create `kf.sdk/src/CommandClient.cpp`:

```cpp
#include "kf/sdk/CommandClient.hpp"

#include "kf/sdk/crypto/OtpService.h"
#include "kf/sdk/udp/IUdpClient.hpp"

#include <algorithm>
#include <chrono>
#include <format>

namespace kf {

    namespace {
        auto isSixDigits(std::string_view text) -> bool {
            return text.size() == 6 && std::all_of(text.begin(), text.end(), [](char c) {
                return c >= '0' && c <= '9';
            });
        }
    } // namespace

    CommandClient::CommandClient(Config config, std::shared_ptr<udp::IUdpClient> udp)
        : _config(std::move(config)), _udp(std::move(udp))
    {
    }

    auto CommandClient::createPacket(const std::string& challengerName,
                                     const std::string& otpSeedOrCode,
                                     Command command,
                                     uint32_t sequenceNumber,
                                     std::optional<int64_t> timestampMs) -> Result<UdpPacket> {
        if (challengerName.empty()) {
            return std::unexpected(makeError(ErrorCode::Protocol, "The challenger name is empty"));
        }
        if (otpSeedOrCode.empty()) {
            return std::unexpected(makeError(ErrorCode::Protocol, "The OTP seed or code is empty"));
        }

        std::string otpCode;
        if (isSixDigits(otpSeedOrCode)) {
            otpCode = otpSeedOrCode;
        } else {
            const auto generated = crypto::OtpService::generateTotp(otpSeedOrCode);
            if (!generated) {
                return std::unexpected(makeError(ErrorCode::Crypto,
                                                 std::format("Cannot generate the TOTP: {}",
                                                             generated.error())));
            }
            otpCode = *generated;
        }

        const auto timestamp = timestampMs.value_or(
            std::chrono::duration_cast<std::chrono::milliseconds>(
                std::chrono::system_clock::now().time_since_epoch()).count());

        return UdpPacket{
            .protocolVersion = 1,
            .sequenceNumber = sequenceNumber,
            .timestamp = timestamp,
            .challengerName = challengerName,
            .otpCode = std::move(otpCode),
            .commandText = std::string{kf::toString(command)}
        };
    }

    auto CommandClient::send(const UdpPacket& packet) -> Result<size_t> {
        if (!_udp) {
            return std::unexpected(makeError(ErrorCode::Transport, "The UDP client is not set"));
        }
        return _udp->send(_config.udpHost, _config.udpPort, packet.toJson());
    }

    auto CommandClient::sendCommand(const std::string& challengerName,
                                    const std::string& otpSeedOrCode,
                                    Command command,
                                    uint32_t sequenceNumber) -> Result<size_t> {
        const auto packet = createPacket(challengerName, otpSeedOrCode, command, sequenceNumber);
        if (!packet) {
            return std::unexpected(packet.error());
        }
        return send(*packet);
    }

} // namespace kf
```

- [ ] **Step 6: Register the source and the test in CMake**

Add `src/CommandClient.cpp` to `add_library(kf_sdk …)` and add:

```cmake
    add_executable(test_command tests/test_command.cpp)
    target_link_libraries(test_command PRIVATE kf_sdk)
    target_include_directories(test_command PRIVATE "${CMAKE_CURRENT_SOURCE_DIR}")
    if(MSVC)
        target_compile_options(test_command PRIVATE /W4 /utf-8)
    else()
        target_compile_options(test_command PRIVATE -Wall -Wextra -Wpedantic)
    endif()
```

- [ ] **Step 7: Build and run the test**

Run:

```bash
cmake --build kf.sdk/build --parallel
./kf.sdk/build/test_command
```

Expected: PASS.

- [ ] **Step 8: Commit**

```bash
git add kf.sdk
git commit -m "feat(kf.sdk): add the command client - the signed UDP game commands"
```

---

### Task 11: The `Client` facade

**Files:**
- Create: `kf.sdk/include/kf/sdk/Client.hpp`
- Create: `kf.sdk/src/Client.cpp`
- Create: `kf.sdk/tests/test_client.cpp`
- Modify: `kf.sdk/CMakeLists.txt`

**Interfaces:**
- Consumes: every client of the tasks above.
- Produces: `kf::Client` — the entry point a bot uses.

- [ ] **Step 1: Write the failing test**

Create `kf.sdk/tests/test_client.cpp`:

```cpp
// The facade: one object that holds the configuration, the transports and the
// session, so that a bot logs in once and then fights.

#include "kf/sdk/Client.hpp"
#include "tests/support/FakeHttpClient.hpp"
#include "tests/support/FakeUdpClient.hpp"

#include <iostream>
#include <string>

namespace {

    int failures = 0;

    void check(bool condition, const std::string& what) {
        if (!condition) {
            std::cerr << "[FAIL] " << what << "\n";
            ++failures;
        } else {
            std::cout << "[ok] " << what << "\n";
        }
    }

} // namespace

void test_the_session_is_kept() {
    kf::test::FakeHttpClient http;
    http.responder = [](const std::string&, const std::string&, const std::string&) {
        return kf::http::HttpResponse{403, R"({"result":"denied"})"};
    };
    kf::test::FakeUdpClient udp;

    kf::Client client(kf::Config{}, std::make_shared<kf::test::FakeHttpClient>(http),
                      std::make_shared<kf::test::FakeUdpClient>(udp));

    check(!client.session().has_value(), "there is no session before the login");
    check(!client.login("bot", "secret").has_value(), "the login fails");
    check(!client.session().has_value(), "a failed login leaves no session");
}

void test_the_command_needs_a_session() {
    kf::test::FakeHttpClient http;
    kf::test::FakeUdpClient udp;

    kf::Client client(kf::Config{}, std::make_shared<kf::test::FakeHttpClient>(http),
                      std::make_shared<kf::test::FakeUdpClient>(udp));

    const auto sent = client.sendCommand(kf::Command::Move);
    check(!sent.has_value(), "a command without a session is refused");
    check(udp.sent.empty(), "nothing was sent");
}

int main() {
    test_the_session_is_kept();
    test_the_command_needs_a_session();

    if (failures > 0) {
        std::cerr << failures << " check(s) failed.\n";
        return 1;
    }
    std::cout << "All checks passed.\n";
    return 0;
}
```

- [ ] **Step 2: Run the test to verify it fails**

Run: `cmake --build kf.sdk/build --parallel`

Expected: FAIL — `kf/sdk/Client.hpp` does not exist.

- [ ] **Step 3: Write the header**

Create `kf.sdk/include/kf/sdk/Client.hpp`:

```cpp
// The entry point of the SDK.
//
// A bot logs in once and then fights, so the facade owns the configuration,
// the transports and the session. The clients behind it stay public for a
// caller who wants a different composition.

#ifndef KF_SDK_CLIENT_HPP
#define KF_SDK_CLIENT_HPP

#include "kf/sdk/AuthClient.hpp"
#include "kf/sdk/CommandClient.hpp"
#include "kf/sdk/Config.hpp"
#include "kf/sdk/Enums.hpp"
#include "kf/sdk/LobbyClient.hpp"
#include "kf/sdk/MatchClient.hpp"
#include "kf/sdk/MatchStream.hpp"
#include "kf/sdk/Models.hpp"

#include <memory>
#include <optional>
#include <string>

namespace kf {

    namespace http {
        class IHttpClient;
    }

    namespace udp {
        class IUdpClient;
    }

    class Client {
    public:
        explicit Client(Config config,
                        std::shared_ptr<http::IHttpClient> http = nullptr,
                        std::shared_ptr<udp::IUdpClient> udp = nullptr);

        /// Registers a challenger. Returns the id the server gave it.
        Result<std::string> createChallenger(const std::string& name, const std::string& secret);

        /// The full handshake. The session is kept for the commands and for
        /// the lobby.
        Result<AuthSession> login(const std::string& name, const std::string& secret);

        /// Marks the challenger ready and waits for an opponent.
        Result<LobbyJoin> joinLobby();

        /// The challengers waiting in the lobby.
        Result<LobbyStatus> lobbyStatus();

        /// The current state of a match.
        Result<MatchState> matchState(const std::string& matchId);

        /// Opens the event stream of a match.
        Result<std::unique_ptr<MatchStream>> openStream(const std::string& matchId,
                                                         MatchStream::EventStreamFactory factory = {});

        /// Sends one command as the logged-in challenger.
        Result<size_t> sendCommand(Command command, uint32_t sequenceNumber = 1);

        /// Sends one command as any challenger, given its seed or a code.
        Result<size_t> sendCommandAs(const std::string& challengerName,
                                      const std::string& otpSeedOrCode,
                                      Command command,
                                      uint32_t sequenceNumber = 1);

        /// The session of the last successful login.
        [[nodiscard]] const std::optional<AuthSession>& session() const;

    private:
        Config _config;
        std::shared_ptr<http::IHttpClient> _http;
        std::shared_ptr<udp::IUdpClient> _udp;
        std::optional<AuthSession> _session;
        std::unique_ptr<AuthClient> _auth;
        std::unique_ptr<LobbyClient> _lobby;
        std::unique_ptr<MatchClient> _match;
        std::unique_ptr<CommandClient> _commands;
    };

} // namespace kf

#endif // KF_SDK_CLIENT_HPP
```

- [ ] **Step 4: Write the source**

Create `kf.sdk/src/Client.cpp`:

```cpp
#include "kf/sdk/Client.hpp"

#include "kf/sdk/http/CprHttpClient.hpp"
#include "kf/sdk/udp/UdpClient.hpp"

namespace kf {

    Client::Client(Config config,
                   std::shared_ptr<http::IHttpClient> http,
                   std::shared_ptr<udp::IUdpClient> udp)
        : _config(std::move(config)),
          _http(http ? std::move(http) : std::make_shared<http::CprHttpClient>()),
          _udp(udp ? std::move(udp) : std::make_shared<udp::UdpClient>())
    {
        _auth = std::make_unique<AuthClient>(_config, _http);
        _lobby = std::make_unique<LobbyClient>(_config, _http);
        _match = std::make_unique<MatchClient>(_config, _http);
        _commands = std::make_unique<CommandClient>(_config, _udp);
    }

    auto Client::createChallenger(const std::string& name, const std::string& secret)
        -> Result<std::string>
    {
        return _auth->createChallenger(name, secret);
    }

    auto Client::login(const std::string& name, const std::string& secret) -> Result<AuthSession> {
        auto session = _auth->login(name, secret);
        if (!session) {
            return std::unexpected(session.error());
        }
        _session = *session;
        return *session;
    }

    auto Client::joinLobby() -> Result<LobbyJoin> {
        if (!_session) {
            return std::unexpected(makeError(ErrorCode::Unauthorised,
                                             "There is no session - log in first."));
        }
        return _lobby->join(*_session);
    }

    auto Client::lobbyStatus() -> Result<LobbyStatus> {
        return _lobby->status();
    }

    auto Client::matchState(const std::string& matchId) -> Result<MatchState> {
        return _match->getState(matchId);
    }

    auto Client::openStream(const std::string& matchId, MatchStream::EventStreamFactory factory)
        -> Result<std::unique_ptr<MatchStream>>
    {
        return _match->openStream(matchId, std::move(factory));
    }

    auto Client::sendCommand(Command command, uint32_t sequenceNumber) -> Result<size_t> {
        if (!_session) {
            return std::unexpected(makeError(ErrorCode::Unauthorised,
                                             "There is no session - log in first."));
        }
        return _commands->sendCommand(_session->name, _session->otpSeed, command, sequenceNumber);
    }

    auto Client::sendCommandAs(const std::string& challengerName,
                               const std::string& otpSeedOrCode,
                               Command command,
                               uint32_t sequenceNumber) -> Result<size_t> {
        return _commands->sendCommand(challengerName, otpSeedOrCode, command, sequenceNumber);
    }

    auto Client::session() const -> const std::optional<AuthSession>& {
        return _session;
    }

} // namespace kf
```

The session carries the challenger's **name**, not the token — the UDP packet carries the
name, so `sendCommand` signs with `_session->name` and `_session->otpSeed`. The name is put
into the session by `AuthClient::login` (Task 7).

- [ ] **Step 5: Register the source and the test in CMake**

Add `src/Client.cpp` to `add_library(kf_sdk …)` and add:

```cmake
    add_executable(test_client tests/test_client.cpp)
    target_link_libraries(test_client PRIVATE kf_sdk)
    target_include_directories(test_client PRIVATE "${CMAKE_CURRENT_SOURCE_DIR}")
    if(MSVC)
        target_compile_options(test_client PRIVATE /W4 /utf-8)
    else()
        target_compile_options(test_client PRIVATE -Wall -Wextra -Wpedantic)
    endif()
```

- [ ] **Step 6: Build and run the test**

Run:

```bash
cmake --build kf.sdk/build --parallel
./kf.sdk/build/test_client
```

Expected: PASS.

- [ ] **Step 7: Commit**

```bash
git add kf.sdk
git commit -m "feat(kf.sdk): add the Client facade - login once, then fight"
```

---

### Task 12: The C ABI

**Files:**
- Create: `kf.sdk/include/kf/sdk/c/kf_sdk_types.h`
- Create: `kf.sdk/include/kf/sdk/c/kf_sdk.h`
- Create: `kf.sdk/src/cabi/kf_sdk.cpp`
- Create: `kf.sdk/tests/test_cabi.cpp`
- Modify: `kf.sdk/CMakeLists.txt`

**Interfaces:**
- Consumes: `kf::Client`, `kf::MatchStream`, every model.
- Produces: the `kf_sdk_*` symbols of the spec.

- [ ] **Step 1: Write the C header**

Create `kf.sdk/include/kf/sdk/c/kf_sdk_types.h`:

```c
// The types of the C ABI.
//
// Every string is a fixed buffer and every struct has a fixed layout, so a
// bot in any language can hold them without a marshalling layer. A struct
// only ever grows by appending; kf_sdk_abi_version() tells a caller which
// revision it compiled against.

#ifndef KF_SDK_TYPES_H
#define KF_SDK_TYPES_H

#include <stddef.h>
#include <stdint.h>

#if defined(_WIN32)
#  if defined(KF_SDK_BUILDING_SHARED)
#    define KF_SDK_API __declspec(dllexport)
#  elif defined(KF_SDK_USING_SHARED)
#    define KF_SDK_API __declspec(dllimport)
#  else
#    define KF_SDK_API
#  endif
#else
#  define KF_SDK_API __attribute__((visibility("default")))
#endif

#ifdef __cplusplus
extern "C" {
#endif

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
    KF_SDK_ERR_OUT_OF_MEMORY,
} kf_sdk_status;

typedef struct {
    kf_sdk_status code;
    int          http_status;      /* the server's status, when there was one */
    char         message[256];     /* human-readable; never contains a secret */
} kf_sdk_error;

typedef struct {
    char base_url[256];
    char udp_host[64];
    int  udp_port;
} kf_sdk_config;

typedef struct {
    char name[64];
    char jwt[2048];
    char otp_seed[64];
} kf_sdk_session;

typedef struct { int x; int y; } kf_sdk_position;

typedef enum { KF_SDK_DIR_NORTH = 0, KF_SDK_DIR_EAST, KF_SDK_DIR_SOUTH, KF_SDK_DIR_WEST } kf_sdk_direction;
typedef enum { KF_SDK_WEAPON_SWORD = 0, KF_SDK_WEAPON_SPEAR, KF_SDK_WEAPON_BOW } kf_sdk_main_weapon;
typedef enum {
    KF_SDK_OFFHAND_SHIELD = 0, KF_SDK_OFFHAND_HAMMER, KF_SDK_OFFHAND_GRAPPLING_HOOK
} kf_sdk_offhand_item;
typedef enum {
    KF_SDK_BONUS_HEART = 0, KF_SDK_BONUS_HORSE, KF_SDK_BONUS_REVERSE, KF_SDK_BONUS_RING,
    KF_SDK_BONUS_TP, KF_SDK_BONUS_BOLT, KF_SDK_BONUS_STORM
} kf_sdk_bonus_type;
typedef enum {
    KF_SDK_CMD_MOVE = 0, KF_SDK_CMD_TURN_LEFT, KF_SDK_CMD_TURN_RIGHT,
    KF_SDK_CMD_HIT_MAIN, KF_SDK_CMD_HIT_OFF
} kf_sdk_command;

typedef struct {
    char        id[64];
    char        name[128];
    kf_sdk_position position;
    int         direction;         /* a kf_sdk_direction value */
    int         hit_points;
    int         max_hit_points;
    int         is_alive;
    int         is_shield_active;
    int         main_weapon;       /* a kf_sdk_main_weapon value */
    int         offhand_item;      /* a kf_sdk_offhand_item value */
    int         active_bonus_count;
    char        active_bonuses[8][32];
    int         buffered_moves_count;
} kf_sdk_fighter;

typedef struct {
    char            id[64];
    int             type;          /* a kf_sdk_bonus_type value */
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

typedef struct {
    char name[64];
    int  is_ready;
    char status[32];
    char last_active[32];
    char ready_since[32];
    char avatar_url[256];
    char match_id[64];
    char opponent[64];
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
    char match_id[64];
    char opponent[64];
} kf_sdk_lobby_join;

typedef void (*kf_sdk_frame_callback)(const kf_sdk_frame* frame, void* user_data);
typedef void (*kf_sdk_error_callback)(const kf_sdk_error* error, void* user_data);

#ifdef __cplusplus
}
#endif

#endif /* KF_SDK_TYPES_H */
```

- [ ] **Step 2: Write the umbrella header**

Create `kf.sdk/include/kf/sdk/c/kf_sdk.h`:

```c
// The C ABI of the kf.sdk library.
//
// A bot in any language binds this: an opaque client, an opaque stream and
// plain structs for everything else. No C++ type crosses the boundary and no
// exception does either.

#ifndef KF_SDK_H
#define KF_SDK_H

#include "kf/sdk/c/kf_sdk_types.h"

#ifdef __cplusplus
extern "C" {
#endif

/* The revision of this ABI. A struct grows by appending, so a caller that
   was compiled against an older revision still works. */
KF_SDK_API int kf_sdk_abi_version(void);

KF_SDK_API kf_sdk_client* kf_sdk_client_create(const kf_sdk_config* config, kf_sdk_error* error);
KF_SDK_API void           kf_sdk_client_destroy(kf_sdk_client* client);

KF_SDK_API int kf_sdk_client_create_challenger(kf_sdk_client* client, const char* name,
                                               const char* secret, kf_sdk_error* error);
KF_SDK_API int kf_sdk_client_login(kf_sdk_client* client, const char* name, const char* secret,
                                   kf_sdk_session* out, kf_sdk_error* error);
KF_SDK_API int kf_sdk_client_lobby_join(kf_sdk_client* client, kf_sdk_lobby_join* out, kf_sdk_error* error);
KF_SDK_API int kf_sdk_client_lobby_status(kf_sdk_client* client, kf_sdk_lobby_status* out, kf_sdk_error* error);
KF_SDK_API int kf_sdk_client_match_state(kf_sdk_client* client, const char* match_id,
                                         kf_sdk_match_state* out, kf_sdk_error* error);
KF_SDK_API int kf_sdk_client_open_stream(kf_sdk_client* client, const char* match_id,
                                         kf_sdk_stream** out, kf_sdk_error* error);

KF_SDK_API int kf_sdk_client_send_command(kf_sdk_client* client, int command, uint32_t seq,
                                          kf_sdk_error* error);
KF_SDK_API int kf_sdk_client_send_command_as(kf_sdk_client* client, const char* name,
                                             const char* otp_seed_or_code, int command,
                                             uint32_t seq, kf_sdk_error* error);

/* The stream - both consumption styles. */
KF_SDK_API int  kf_sdk_stream_next(kf_sdk_stream* stream, int timeout_ms, kf_sdk_frame* out,
                                   kf_sdk_error* error);
KF_SDK_API int  kf_sdk_stream_open_cb(kf_sdk_stream* stream, kf_sdk_frame_callback on_frame,
                                      kf_sdk_error_callback on_error, void* user_data);
KF_SDK_API void kf_sdk_stream_close(kf_sdk_stream* stream);
KF_SDK_API void kf_sdk_stream_destroy(kf_sdk_stream* stream);

/* The JSON escape hatch - everything the structs do not carry. */
KF_SDK_API int kf_sdk_match_state_to_json(const kf_sdk_match_state* state, char* buffer,
                                          size_t buffer_size);
KF_SDK_API int kf_sdk_frame_to_json(const kf_sdk_frame* frame, char* buffer, size_t buffer_size);

#ifdef __cplusplus
}
#endif

#endif /* KF_SDK_H */
```

The opaque handles are declared in the types header — add there:

```c
typedef struct kf_sdk_client kf_sdk_client;
typedef struct kf_sdk_stream kf_sdk_stream;
```

- [ ] **Step 3: Write the failing test**

Create `kf.sdk/tests/test_cabi.cpp`:

```cpp
// The C ABI: the status codes, the marshalling of the structs and the two
// ways of consuming the stream.
//
// The test is written in C++ but calls the library exactly the way a foreign
// language does: through the C header.

#include "kf/sdk/c/kf_sdk.h"

#include <cstring>
#include <iostream>
#include <string>

namespace {

    int failures = 0;

    void check(bool condition, const std::string& what) {
        if (!condition) {
            std::cerr << "[FAIL] " << what << "\n";
            ++failures;
        } else {
            std::cout << "[ok] " << what << "\n";
        }
    }

} // namespace

void test_the_abi_version() {
    check(kf_sdk_abi_version() >= 1, "the ABI reports its revision");
}

void test_the_client_is_created_and_destroyed() {
    kf_sdk_config config{};
    std::strncpy(config.base_url, "http://localhost:5000/api", sizeof(config.base_url) - 1);
    std::strncpy(config.udp_host, "127.0.0.1", sizeof(config.udp_host) - 1);
    config.udp_port = 5050;

    kf_sdk_error error{};
    kf_sdk_client* client = kf_sdk_client_create(&config, &error);
    check(client != nullptr, "the client is created");
    kf_sdk_client_destroy(client);
}

void test_a_failed_call_reports_the_error() {
    kf_sdk_config config{};
    std::strncpy(config.base_url, "http://127.0.0.1:1/api", sizeof(config.base_url) - 1);
    std::strncpy(config.udp_host, "127.0.0.1", sizeof(config.udp_host) - 1);
    config.udp_port = 5050;

    kf_sdk_error error{};
    kf_sdk_client* client = kf_sdk_client_create(&config, &error);
    check(client != nullptr, "the client is created");

    const int status = kf_sdk_client_login(client, "bot", "secret", nullptr, &error);
    check(status != KF_SDK_OK, "the login against a dead server fails");
    check(error.message[0] != '\0', "the error carries a message");

    kf_sdk_client_destroy(client);
}

void test_the_json_escape_hatch() {
    kf_sdk_match_state state{};
    std::strncpy(state.match_id, "1", sizeof(state.match_id) - 1);
    state.turn_number = 5;

    char buffer[512]{};
    const int written = kf_sdk_match_state_to_json(&state, buffer, sizeof(buffer));
    check(written > 0, "the state is written");
    check(std::string(buffer).find("\"matchId\":\"1\"") != std::string::npos, "the JSON carries the id");
    check(std::string(buffer).find("\"turnNumber\":5") != std::string::npos, "the JSON carries the turn");
}

int main() {
    test_the_abi_version();
    test_the_client_is_created_and_destroyed();
    test_a_failed_call_reports_the_error();
    test_the_json_escape_hatch();

    if (failures > 0) {
        std::cerr << failures << " check(s) failed.\n";
        return 1;
    }
    std::cout << "All checks passed.\n";
    return 0;
}
```

- [ ] **Step 4: Run the test to verify it fails**

Run: `cmake --build kf.sdk/build --parallel`

Expected: FAIL — the C ABI is not implemented yet.

- [ ] **Step 5: Write the implementation**

Create `kf.sdk/src/cabi/kf_sdk.cpp`:

```cpp
// The C ABI: the wrapper that turns the C++ objects into the plain structs
// and the status codes of the header.
//
// Nothing throws across the boundary: every call catches and reports.

#include "kf/sdk/c/kf_sdk.h"

#include "kf/sdk/Client.hpp"
#include "kf/sdk/MatchStream.hpp"

#include <algorithm>
#include <cstring>
#include <exception>
#include <memory>
#include <nlohmann/json.hpp>
#include <string>

namespace {

    struct kf_sdk_client {
        kf::Config config;
        std::unique_ptr<kf::Client> client;
    };

    struct kf_sdk_stream {
        std::unique_ptr<kf::MatchStream> stream;
    };

    void copyString(char* destination, std::size_t size, std::string_view value) {
        if (destination == nullptr || size == 0) {
            return;
        }
        const auto count = std::min(value.size(), size - 1);
        if (count > 0) {
            std::memcpy(destination, value.data(), count);
        }
        destination[count] = '\0';
    }

    template <std::size_t N>
    void copyString(char (&destination)[N], std::string_view value) {
        copyString(destination, N, value);
    }

    auto statusOf(kf::ErrorCode code) -> kf_sdk_status {
        switch (code) {
            case kf::ErrorCode::Ok:           return KF_SDK_OK;
            case kf::ErrorCode::Transport:    return KF_SDK_ERR_TRANSPORT;
            case kf::ErrorCode::HttpStatus:   return KF_SDK_ERR_HTTP_STATUS;
            case kf::ErrorCode::Crypto:       return KF_SDK_ERR_CRYPTO;
            case kf::ErrorCode::Protocol:     return KF_SDK_ERR_PROTOCOL;
            case kf::ErrorCode::Timeout:      return KF_SDK_ERR_TIMEOUT;
            case kf::ErrorCode::Conflict:     return KF_SDK_ERR_CONFLICT;
            case kf::ErrorCode::Unauthorised: return KF_SDK_ERR_UNAUTHORISED;
            case kf::ErrorCode::NotFound:     return KF_SDK_ERR_NOT_FOUND;
            case kf::ErrorCode::OutOfMemory:  return KF_SDK_ERR_OUT_OF_MEMORY;
        }
        return KF_SDK_ERR_TRANSPORT;
    }

    /// Turns a C command number into the enum. A number outside the enum is a
    /// protocol error, not a command: casting it blindly would send "move" on
    /// the wire for a value the caller never chose.
    auto commandOf(int value) -> std::optional<kf::Command> {
        switch (value) {
            case 0: return kf::Command::Move;
            case 1: return kf::Command::TurnLeft;
            case 2: return kf::Command::TurnRight;
            case 3: return kf::Command::HitMain;
            case 4: return kf::Command::HitOff;
            default: return std::nullopt;
        }
    }

    void reportError(kf_sdk_error* error, const kf::Error& source) {
        if (error == nullptr) {
            return;
        }
        error->code = statusOf(source.code);
        error->http_status = source.httpStatus;
        copyString(error->message, sizeof(error->message), source.message);
    }

    void clearError(kf_sdk_error* error) {
        if (error == nullptr) {
            return;
        }
        error->code = KF_SDK_OK;
        error->http_status = 0;
        error->message[0] = '\0';
    }

    auto directionOf(std::string_view text) -> int {
        const auto parsed = kf::parseDirection(text);
        return parsed ? static_cast<int>(*parsed) : 0;
    }

    auto weaponOf(std::string_view text) -> int {
        const auto parsed = kf::parseMainWeapon(text);
        return parsed ? static_cast<int>(*parsed) : 0;
    }

    auto offhandOf(std::string_view text) -> int {
        const auto parsed = kf::parseOffhandItem(text);
        return parsed ? static_cast<int>(*parsed) : 0;
    }

    void copyFighter(kf_sdk_fighter& target, const kf::FighterState& source) {
        copyString(target.id, sizeof(target.id), source.id);
        copyString(target.name, sizeof(target.name), source.name);
        target.position = {source.position.x, source.position.y};
        target.direction = directionOf(source.direction);
        target.hit_points = source.hitPoints;
        target.max_hit_points = source.maxHitPoints;
        target.is_alive = source.isAlive ? 1 : 0;
        target.is_shield_active = source.isShieldActive ? 1 : 0;
        target.main_weapon = weaponOf(source.mainWeapon);
        target.offhand_item = offhandOf(source.offhandItem);

        target.active_bonus_count =
            static_cast<int>(std::min<std::size_t>(source.activeBonuses.size(), 8));
        for (int i = 0; i < target.active_bonus_count; ++i) {
            copyString(target.active_bonuses[i], sizeof(target.active_bonuses[i]),
                       source.activeBonuses[static_cast<std::size_t>(i)]);
        }
        target.buffered_moves_count = source.bufferedMovesCount;
    }

    void copyState(kf_sdk_match_state& target, const kf::MatchState& source) {
        copyString(target.match_id, sizeof(target.match_id), source.matchId);
        copyString(target.status, sizeof(target.status), source.status);
        copyString(target.winner, sizeof(target.winner), source.winner);
        target.turn_number = source.turnNumber;
        target.bounds_min = {source.boundsMin.x, source.boundsMin.y};
        target.bounds_max = {source.boundsMax.x, source.boundsMax.y};
        copyFighter(target.fighter1, source.fighter1);
        copyFighter(target.fighter2, source.fighter2);

        target.bonus_count = static_cast<int>(std::min<std::size_t>(source.bonuses.size(), 16));
        for (int i = 0; i < target.bonus_count; ++i) {
            const auto& bonus = source.bonuses[static_cast<std::size_t>(i)];
            auto& targetBonus = target.bonuses[i];
            copyString(targetBonus.id, sizeof(targetBonus.id), bonus.id);
            const auto parsedBonus = kf::parseBonusType(bonus.type);
            targetBonus.type = parsedBonus ? static_cast<int>(*parsedBonus) : 0;
            targetBonus.position = {bonus.position.x, bonus.position.y};
            targetBonus.hit_points = bonus.hitPoints;
            targetBonus.is_collected = bonus.isCollected ? 1 : 0;
            targetBonus.is_destroyed = bonus.isDestroyed ? 1 : 0;
        }
    }

    void copyFrame(kf_sdk_frame& target, const kf::MatchEventFrame& source) {
        target.has_frame = 1;
        copyString(target.match_id, sizeof(target.match_id), source.matchId);
        target.kind = source.kind == "turn" ? 1 : 0;
        target.turn_number = source.turnNumber;

        target.event_count = static_cast<int>(std::min<std::size_t>(source.events.size(), 32));
        for (int i = 0; i < target.event_count; ++i) {
            const auto& event = source.events[static_cast<std::size_t>(i)];
            auto& targetEvent = target.events[i];
            copyString(targetEvent.event_type, sizeof(targetEvent.event_type), event.eventType);
            copyString(targetEvent.description, sizeof(targetEvent.description), event.description);
            copyString(targetEvent.subject_id, sizeof(targetEvent.subject_id), event.subjectId);
            targetEvent.has_position = event.hasPosition ? 1 : 0;
            targetEvent.position = {event.position.x, event.position.y};
            targetEvent.has_value = event.hasValue ? 1 : 0;
            targetEvent.value = event.value;
        }

        copyState(target.state, source.state);
    }

} // namespace

extern "C" {

int kf_sdk_abi_version(void) {
    return 1;
}

kf_sdk_client* kf_sdk_client_create(const kf_sdk_config* config, kf_sdk_error* error) {
    clearError(error);
    try {
        auto client = std::make_unique<kf_sdk_client>();
        if (config != nullptr) {
            // The C config carries the base URL and the UDP target; the
            // endpoints are derived from the base again.
            client->config = kf::Config{std::string(config->base_url)};
            client->config.udpHost = config->udp_host;
            client->config.udpPort = config->udp_port;
        }
        client->client = std::make_unique<kf::Client>(client->config);
        return client.release();
    } catch (const std::exception& e) {
        reportError(error, kf::makeError(kf::ErrorCode::Transport, e.what()));
        return nullptr;
    }
}

void kf_sdk_client_destroy(kf_sdk_client* client) {
    delete client;
}

int kf_sdk_client_create_challenger(kf_sdk_client* client, const char* name, const char* secret,
                                    kf_sdk_error* error) {
    clearError(error);
    if (client == nullptr || name == nullptr || secret == nullptr) {
        reportError(error, kf::makeError(kf::ErrorCode::Protocol, "A null argument was passed."));
        return KF_SDK_ERR_PROTOCOL;
    }
    const auto result = client->client->createChallenger(name, secret);
    if (!result) {
        reportError(error, result.error());
        return statusOf(result.error().code);
    }
    return KF_SDK_OK;
}

int kf_sdk_client_login(kf_sdk_client* client, const char* name, const char* secret,
                        kf_sdk_session* out, kf_sdk_error* error) {
    clearError(error);
    if (client == nullptr || name == nullptr || secret == nullptr) {
        reportError(error, kf::makeError(kf::ErrorCode::Protocol, "A null argument was passed."));
        return KF_SDK_ERR_PROTOCOL;
    }

    const auto session = client->client->login(name, secret);
    if (!session) {
        reportError(error, session.error());
        return statusOf(session.error().code);
    }

    if (out != nullptr) {
        copyString(out->name, sizeof(out->name), session->name);
        copyString(out->jwt, sizeof(out->jwt), session->jwt);
        copyString(out->otp_seed, sizeof(out->otp_seed), session->otpSeed);
    }
    return KF_SDK_OK;
}

int kf_sdk_client_lobby_join(kf_sdk_client* client, kf_sdk_lobby_join* out, kf_sdk_error* error) {
    clearError(error);
    if (client == nullptr) {
        reportError(error, kf::makeError(kf::ErrorCode::Protocol, "A null argument was passed."));
        return KF_SDK_ERR_PROTOCOL;
    }

    const auto joined = client->client->joinLobby();
    if (!joined) {
        reportError(error, joined.error());
        return statusOf(joined.error().code);
    }

    if (out != nullptr) {
        out->success = joined->success ? 1 : 0;
        copyString(out->message, sizeof(out->message), joined->message);
        copyString(out->match_id, sizeof(out->match_id), joined->matchId);
        copyString(out->opponent, sizeof(out->opponent), joined->opponent);
    }
    return KF_SDK_OK;
}

int kf_sdk_client_lobby_status(kf_sdk_client* client, kf_sdk_lobby_status* out,
                               kf_sdk_error* error) {
    clearError(error);
    if (client == nullptr) {
        reportError(error, kf::makeError(kf::ErrorCode::Protocol, "A null argument was passed."));
        return KF_SDK_ERR_PROTOCOL;
    }

    const auto status = client->client->lobbyStatus();
    if (!status) {
        reportError(error, status.error());
        return statusOf(status.error().code);
    }

    if (out != nullptr) {
        out->waiting_count = status->waitingCount;
        out->queue_count = static_cast<int>(std::min<std::size_t>(status->queue.size(), 8));
        for (int i = 0; i < out->queue_count; ++i) {
            copyString(out->queue[i], sizeof(out->queue[i]),
                       status->queue[static_cast<std::size_t>(i)]);
        }
        out->player_count =
            static_cast<int>(std::min<std::size_t>(status->players.size(), 16));
        for (int i = 0; i < out->player_count; ++i) {
            const auto& player = status->players[static_cast<std::size_t>(i)];
            auto& target = out->players[i];
            copyString(target.name, sizeof(target.name), player.name);
            target.is_ready = player.isReady ? 1 : 0;
            copyString(target.status, sizeof(target.status), player.status);
            copyString(target.last_active, sizeof(target.last_active), player.lastActive);
            copyString(target.ready_since, sizeof(target.ready_since), player.readySince);
            copyString(target.avatar_url, sizeof(target.avatar_url), player.avatarUrl);
            copyString(target.match_id, sizeof(target.match_id), player.matchId);
            copyString(target.opponent, sizeof(target.opponent), player.opponent);
        }
    }
    return KF_SDK_OK;
}

int kf_sdk_client_match_state(kf_sdk_client* client, const char* match_id,
                              kf_sdk_match_state* out, kf_sdk_error* error) {
    clearError(error);
    if (client == nullptr || match_id == nullptr) {
        reportError(error, kf::makeError(kf::ErrorCode::Protocol, "A null argument was passed."));
        return KF_SDK_ERR_PROTOCOL;
    }

    const auto state = client->client->matchState(match_id);
    if (!state) {
        reportError(error, state.error());
        return statusOf(state.error().code);
    }

    if (out != nullptr) {
        copyState(*out, *state);
    }
    return KF_SDK_OK;
}

int kf_sdk_client_open_stream(kf_sdk_client* client, const char* match_id, kf_sdk_stream** out,
                              kf_sdk_error* error) {
    clearError(error);
    if (client == nullptr || match_id == nullptr || out == nullptr) {
        reportError(error, kf::makeError(kf::ErrorCode::Protocol, "A null argument was passed."));
        return KF_SDK_ERR_PROTOCOL;
    }

    const auto stream = client->client->openStream(match_id);
    if (!stream) {
        reportError(error, stream.error());
        return statusOf(stream.error().code);
    }

    auto handle = std::make_unique<kf_sdk_stream>();
    handle->stream = std::move(*stream);
    *out = handle.release();
    return KF_SDK_OK;
}

int kf_sdk_client_send_command(kf_sdk_client* client, int command, uint32_t seq,
                               kf_sdk_error* error) {
    clearError(error);
    if (client == nullptr) {
        reportError(error, kf::makeError(kf::ErrorCode::Protocol, "A null argument was passed."));
        return KF_SDK_ERR_PROTOCOL;
    }

    const auto parsed = commandOf(command);
    if (!parsed) {
        reportError(error, kf::makeError(kf::ErrorCode::Protocol,
                                         "The command number is not one of the five commands."));
        return KF_SDK_ERR_PROTOCOL;
    }

    const auto sent = client->client->sendCommand(*parsed, seq);
    if (!sent) {
        reportError(error, sent.error());
        return statusOf(sent.error().code);
    }
    return KF_SDK_OK;
}

int kf_sdk_client_send_command_as(kf_sdk_client* client, const char* name,
                                  const char* otp_seed_or_code, int command, uint32_t seq,
                                  kf_sdk_error* error) {
    clearError(error);
    if (client == nullptr || name == nullptr || otp_seed_or_code == nullptr) {
        reportError(error, kf::makeError(kf::ErrorCode::Protocol, "A null argument was passed."));
        return KF_SDK_ERR_PROTOCOL;
    }

    const auto parsed = commandOf(command);
    if (!parsed) {
        reportError(error, kf::makeError(kf::ErrorCode::Protocol,
                                         "The command number is not one of the five commands."));
        return KF_SDK_ERR_PROTOCOL;
    }

    const auto sent = client->client->sendCommandAs(name, otp_seed_or_code, *parsed, seq);
    if (!sent) {
        reportError(error, sent.error());
        return statusOf(sent.error().code);
    }
    return KF_SDK_OK;
}

int kf_sdk_stream_next(kf_sdk_stream* stream, int timeout_ms, kf_sdk_frame* out,
                       kf_sdk_error* error) {
    clearError(error);
    if (stream == nullptr || out == nullptr) {
        reportError(error, kf::makeError(kf::ErrorCode::Protocol, "A null argument was passed."));
        return KF_SDK_ERR_PROTOCOL;
    }

    *out = kf_sdk_frame{};

    const auto frame = stream->stream->poll(std::chrono::milliseconds(timeout_ms));
    if (!frame) {
        reportError(error, frame.error());
        return statusOf(frame.error().code);
    }
    if (!frame->has_value()) {
        return KF_SDK_OK;   // the wait expired, no frame
    }

    copyFrame(*out, **frame);
    return KF_SDK_OK;
}

int kf_sdk_stream_open_cb(kf_sdk_stream* stream, kf_sdk_frame_callback on_frame,
                          kf_sdk_error_callback on_error, void* user_data) {
    clearError(nullptr);
    if (stream == nullptr || on_frame == nullptr) {
        return KF_SDK_ERR_PROTOCOL;
    }

    stream->stream->onFrame([on_frame, user_data](const kf::MatchEventFrame& frame) {
        kf_sdk_frame copy{};
        copyFrame(copy, frame);
        on_frame(&copy, user_data);
    });

    if (on_error != nullptr) {
        // The end of the stream is reported through the poll; the callback
        // form only carries the frames.
    }
    return KF_SDK_OK;
}

void kf_sdk_stream_close(kf_sdk_stream* stream) {
    if (stream != nullptr && stream->stream) {
        stream->stream->close();
    }
}

void kf_sdk_stream_destroy(kf_sdk_stream* stream) {
    delete stream;
}

int kf_sdk_match_state_to_json(const kf_sdk_match_state* state, char* buffer,
                               size_t buffer_size) {
    if (state == nullptr || buffer == nullptr || buffer_size == 0) {
        return 0;
    }

    nlohmann::json json{
        {"matchId", state->match_id},
        {"status", state->status},
        {"winner", state->winner},
        {"turnNumber", state->turn_number},
        {"boundsMin", {{"x", state->bounds_min.x}, {"y", state->bounds_min.y}}},
        {"boundsMax", {{"x", state->bounds_max.x}, {"y", state->bounds_max.y}}}
    };

    const auto dumped = json.dump();
    if (dumped.size() >= buffer_size) {
        return 0;   // the buffer is too small
    }
    std::memcpy(buffer, dumped.data(), dumped.size());
    buffer[dumped.size()] = '\0';
    return static_cast<int>(dumped.size());
}

int kf_sdk_frame_to_json(const kf_sdk_frame* frame, char* buffer, size_t buffer_size) {
    if (frame == nullptr || buffer == nullptr || buffer_size == 0) {
        return 0;
    }

    nlohmann::json json{
        {"matchId", frame->match_id},
        {"kind", frame->kind == 1 ? "turn" : "state"},
        {"turnNumber", frame->turn_number}
    };

    const auto dumped = json.dump();
    if (dumped.size() >= buffer_size) {
        return 0;
    }
    std::memcpy(buffer, dumped.data(), dumped.size());
    buffer[dumped.size()] = '\0';
    return static_cast<int>(dumped.size());
}

} // extern "C"
```

- [ ] **Step 6: Register the shared library and the test in CMake**

In `kf.sdk/CMakeLists.txt`, add:

```cmake
add_library(kf_sdk_c SHARED src/cabi/kf_sdk.cpp)

target_link_libraries(kf_sdk_c PRIVATE kf_sdk)

set_target_properties(kf_sdk_c PROPERTIES
        CXX_VISIBILITY_PRESET hidden
        VISIBILITY_INLINES_HIDDEN ON
        POSITION_INDEPENDENT_CODE ON
)

target_compile_definitions(kf_sdk_c PRIVATE KF_SDK_BUILDING_SHARED)

target_include_directories(kf_sdk_c PUBLIC
        "$<BUILD_INTERFACE:${CMAKE_CURRENT_SOURCE_DIR}/include>"
        "$<INSTALL_INTERFACE:include>"
)

if(MSVC)
    target_compile_options(kf_sdk_c PRIVATE /W4 /utf-8)
else()
    target_compile_options(kf_sdk_c PRIVATE -Wall -Wextra -Wpedantic)
endif()
```

and add the test:

```cmake
    add_executable(test_cabi tests/test_cabi.cpp)
    target_link_libraries(test_cabi PRIVATE kf_sdk_c)
    if(MSVC)
        target_compile_options(test_cabi PRIVATE /W4 /utf-8)
    else()
        target_compile_options(test_cabi PRIVATE -Wall -Wextra -Wpedantic)
    endif()
```

- [ ] **Step 7: Build and run the test**

Run:

```bash
cmake --build kf.sdk/build --parallel
./kf.sdk/build/test_cabi
```

Expected: PASS.

- [ ] **Step 8: Commit**

```bash
git add kf.sdk
git commit -m "feat(kf.sdk): add the C ABI - a stable surface for bots in other languages"
```

---

### Task 13: The install and the exported package

**Files:**
- Create: `kf.sdk/cmake/kf.sdkConfig.cmake.in`
- Modify: `kf.sdk/CMakeLists.txt`
- Create: `kf.sdk/tests/consumer/CMakeLists.txt`
- Create: `kf.sdk/tests/consumer/main.cpp`

**Interfaces:**
- Consumes: the targets `kf_sdk` and `kf_sdk_c`.
- Produces: an installable package `kf.sdk` with the targets `kf::sdk` and `kf::sdk_c`.

- [ ] **Step 1: Write the package config template**

Create `kf.sdk/cmake/kf.sdkConfig.cmake.in`:

```cmake
@PACKAGE_INIT@

include(CMakeFindDependencyMacro)

# cpr installs its own config in the default (system cURL) configuration. In
# the bundled-cURL configuration it cannot be exported, so the package says so
# instead of failing with a missing target.
if(NOT @KF_SDK_CPR_EXPORTABLE@)
    message(FATAL_ERROR
            "kf.sdk was built with CPR_USE_SYSTEM_CURL=OFF, so cpr cannot be exported. "
            "Use the in-tree add_subdirectory() instead.")
endif()

find_dependency(OpenSSL)
find_dependency(nlohmann_json 3.11.3 CONFIG)
find_dependency(cpr 1.10.5 CONFIG)

include("${CMAKE_CURRENT_LIST_DIR}/kf.sdkTargets.cmake")

check_required_components(kf.sdk)
```

- [ ] **Step 2: Add the install rules**

In `kf.sdk/CMakeLists.txt`, at the end of the file:

```cmake
option(KF_SDK_INSTALL "Generate the install rules for kf.sdk" ON)

if(KF_SDK_INSTALL)
    include(GNUInstallDirs)
    include(CMakePackageConfigHelpers)

    # cpr exports itself only in the system-cURL configuration.
    if(CPR_USE_SYSTEM_CURL)
        set(KF_SDK_CPR_EXPORTABLE ON)
    else()
        set(KF_SDK_CPR_EXPORTABLE OFF)
    endif()

    install(TARGETS kf_sdk kf_sdk_c
            EXPORT kf_sdk_targets
            ARCHIVE DESTINATION ${CMAKE_INSTALL_LIBDIR}
            LIBRARY DESTINATION ${CMAKE_INSTALL_LIBDIR}
            RUNTIME DESTINATION ${CMAKE_INSTALL_BINDIR}
            INCLUDES DESTINATION ${CMAKE_INSTALL_INCLUDEDIR})

    install(DIRECTORY include/ DESTINATION ${CMAKE_INSTALL_INCLUDEDIR})

    install(EXPORT kf_sdk_targets
            FILE kf.sdkTargets.cmake
            NAMESPACE kf::
            DESTINATION ${CMAKE_INSTALL_LIBDIR}/cmake/kf.sdk)

    configure_package_config_file(cmake/kf.sdkConfig.cmake.in
            "${CMAKE_CURRENT_BINARY_DIR}/kf.sdkConfig.cmake"
            INSTALL_DESTINATION ${CMAKE_INSTALL_LIBDIR}/cmake/kf.sdk)

    write_basic_package_version_file(
            "${CMAKE_CURRENT_BINARY_DIR}/kf.sdkConfigVersion.cmake"
            VERSION ${PROJECT_VERSION}
            COMPATIBILITY SameMajorVersion)

    install(FILES
            "${CMAKE_CURRENT_BINARY_DIR}/kf.sdkConfig.cmake"
            "${CMAKE_CURRENT_BINARY_DIR}/kf.sdkConfigVersion.cmake"
            DESTINATION ${CMAKE_INSTALL_LIBDIR}/cmake/kf.sdk)
endif()
```

- [ ] **Step 3: Write the consumer project**

Create `kf.sdk/tests/consumer/main.cpp`:

```cpp
// A project that consumes the installed package. It is the proof that the
// export works: it knows nothing about the SDK's sources.

#include "kf/sdk/Client.hpp"
#include "kf/sdk/c/kf_sdk.h"

#include <iostream>

int main() {
    const kf::Config config;
    kf::Client client(config);

    std::cout << "base url: " << config.baseUrl << "\n";
    std::cout << "abi version: " << kf_sdk_abi_version() << "\n";
    std::cout << "kf::sdk is usable\n";
    return 0;
}
```

Create `kf.sdk/tests/consumer/CMakeLists.txt`:

```cmake
cmake_minimum_required(VERSION 3.28)
project(kf_sdk_consumer LANGUAGES CXX)

set(CMAKE_CXX_STANDARD 23)
set(CMAKE_CXX_STANDARD_REQUIRED ON)
set(CMAKE_CXX_EXTENSIONS OFF)

find_package(kf.sdk REQUIRED)

add_executable(kf_sdk_consumer main.cpp)
target_link_libraries(kf_sdk_consumer PRIVATE kf::sdk kf::sdk_c)
```

- [ ] **Step 4: Install and build the consumer**

Run:

```bash
cmake -S kf.sdk -B kf.sdk/build -DCMAKE_BUILD_TYPE=Release -DCMAKE_INSTALL_PREFIX=/tmp/kf-sdk-prefix
cmake --build kf.sdk/build --parallel
cmake --install kf.sdk/build

cmake -S kf.sdk/tests/consumer -B /tmp/kf-sdk-consumer -DCMAKE_BUILD_TYPE=Release -DCMAKE_PREFIX_PATH=/tmp/kf-sdk-prefix
cmake --build /tmp/kf-sdk-consumer --parallel
/tmp/kf-sdk-consumer/kf_sdk_consumer
```

Expected: PASS — the consumer prints the base URL, the ABI version and `kf::sdk is usable`.

If the consumer fails with "could not find a package configuration file provided by cpr", cpr's own config was not installed into the prefix — check that `CPR_USE_SYSTEM_CURL` was `ON` at configure time.

- [ ] **Step 5: Commit**

```bash
git add kf.sdk
git commit -m "build(kf.sdk): add the install rules and the exported CMake package"
```

---

### Task 14: The SDK readme

**Files:**
- Create: `kf.sdk/readme.md`

**Interfaces:**
- Consumes: everything above.
- Produces: the documentation of the library.

- [ ] **Step 1: Write the readme**

Create `kf.sdk/readme.md`:

```markdown
# kf.sdk

The C++ library of the KnightFight protocol.

`kf.sdk` owns the client half of the game protocol: the encrypted auth
handshake, the lobby, the match state and the match stream, and the UDP game
commands. The desktop client `kf.client` links it, and a bot — in C++ or in
any language with an FFI — is written against it.

It is a **protocol** library, not a bot framework. There is no event loop, no
strategy interface and no rules mirror: the SDK carries the protocol, the bot
decides what to do with it.

## What it offers

| Capability | The C++ API | The C ABI |
|---|---|---|
| Register a challenger | `Client::createChallenger` | `kf_sdk_client_create_challenger` |
| Log in | `Client::login` | `kf_sdk_client_login` |
| Wait for an opponent | `Client::joinLobby` | `kf_sdk_client_lobby_join` |
| The lobby status | `Client::lobbyStatus` | `kf_sdk_client_lobby_status` |
| The state of a match | `Client::matchState` | `kf_sdk_client_match_state` |
| The turns of a match | `Client::openStream` | `kf_sdk_client_open_stream` |
| Send a command | `Client::sendCommand` | `kf_sdk_client_send_command` |

The protocol vocabulary — `Direction`, `MainWeapon`, `OffhandItem`,
`BonusType`, `Command` — lives in `kf/sdk/Enums.hpp` and is the only place
the names of the wire format are written down.

## Building

```shell
cmake -S kf.sdk -B kf.sdk/build -DCMAKE_BUILD_TYPE=Release
cmake --build kf.sdk/build --parallel
```

The dependencies are fetched at configure time — cpr 1.10.5 and
nlohmann-json 3.11.3 — so the first configure needs the network. OpenSSL comes
from the system.

| Port | What |
|---|---|
| 5000 | the HTTP API in development |
| 5050 | the UDP game protocol (5051 for a locally started API) |

## Using it from C++

```cpp
#include "kf/sdk/Client.hpp"

int main() {
    kf::Config config;                    // http://localhost:5000/api, udp 5050
    kf::Client client(config);

    auto session = client.login("my_bot", "s3cret");
    if (!session) return 1;

    auto joined = client.joinLobby();     // waits up to 60 seconds
    if (!joined) return 1;

    auto stream = client.openStream(joined->matchId);
    if (!stream) return 1;

    while (auto frame = (*stream)->poll(std::chrono::seconds(5))) {
        if (!*frame) continue;            // the wait expired, no frame
        const auto& state = (*frame)->state;

        kf::Command command = decide(state);   // the bot's own decision
        if (!client.sendCommand(command)) break;
    }
}
```

## Using it from another language

The C ABI is a stable surface: opaque handles, plain structs and status codes.
Build the shared library and bind it.

```shell
cmake -S kf.sdk -B kf.sdk/build -DCMAKE_BUILD_TYPE=Release -DCMAKE_INSTALL_PREFIX=/usr/local
cmake --build kf.sdk/build --parallel
cmake --install kf.sdk/build
```

```c
#include "kf/sdk/c/kf_sdk.h"

kf_sdk_config config = {0};
snprintf(config.base_url, sizeof(config.base_url), "http://localhost:5000/api");

kf_sdk_error error = {0};
kf_sdk_client* client = kf_sdk_client_create(&config, &error);

kf_sdk_session session = {0};
if (kf_sdk_client_login(client, "my_bot", "s3cret", &session, &error) != KF_SDK_OK) {
    fprintf(stderr, "%s\n", error.message);
}
```

The stream has two shapes: `kf_sdk_stream_next` polls for the next frame, and
`kf_sdk_stream_open_cb` hands every frame to a callback on a background
thread. Both are built on one implementation.

## Tests

The tests are standalone executables with their own `main()`. None is
registered with CTest, so `ctest` finds nothing — run them directly:

```shell
./kf.sdk/build/test_sdk
./kf.sdk/build/test_enums
./kf.sdk/build/test_models
./kf.sdk/build/test_otp
./kf.sdk/build/test_sse
./kf.sdk/build/test_udp
./kf.sdk/build/test_auth
./kf.sdk/build/test_lobby
./kf.sdk/build/test_match
./kf.sdk/build/test_stream
./kf.sdk/build/test_command
./kf.sdk/build/test_client
./kf.sdk/build/test_cabi
```

They use a counting `check` helper and not `assert`: a release build defines
`NDEBUG`, and `assert` would compile the whole file away, so the executable
would report success while testing nothing.

## Layout

```
include/kf/sdk/      # the C++ API
include/kf/sdk/c/    # the C ABI
src/                 # the implementation
tests/               # the tests and their fakes
```
```

- [ ] **Step 2: Commit**

```bash
git add kf.sdk
git commit -m "docs(kf.sdk): document the library, the C ABI and the bot loop"
```

---

## Self-Review

**Spec coverage**

| The spec asks for | The task that does it |
|---|---|
| §5 the C++ API, `Config`, `Error`, `Result` | Task 1 |
| §5 the protocol vocabulary | Task 2 |
| §5 the models and the UDP packet | Task 3 |
| §5 the session, the facade, the clients | Tasks 7, 8, 9, 10, 11 |
| §5 the match stream, both consumption styles | Task 9 |
| §5 the transport interfaces | Tasks 5, 6 |
| §6 the C ABI, the types, the functions, the JSON hatch | Task 12 |
| §7 the targets, the dependencies, the install, the export | Tasks 1, 13 |
| §8 the migration of `kf.client` | the second plan |
| §9 the error handling | Task 1 (the codes), every task (the mapping) |
| §10 the documentation | Task 14, the second plan (the repo docs) |

**Deviations from the spec, and why**

1. **`Config` holds absolute URLs, not a base URL plus paths.** The desktop
   client overrides single endpoints (`--login-url`, `--match-state-url`), and
   a base-plus-paths model cannot carry an absolute override. The default
   constructor still derives every endpoint from the base URL, so the common
   case is unchanged.
2. **The models keep the wire strings; the enums are a typed view over them.**
   The spec said the enums "replace" the raw strings. Parsing the strings into
   enums would make an unknown value a parse error, and a new weapon on the
   server would then break every bot. The models keep what the server sent, and
   `parseDirection` and friends give the typed value when it is known.
3. **`SseClient` became `IEventStream` + `CprEventStream`.** The match stream
   needs to read the stream on a thread of its own and to be testable, so the
   reader sits behind an interface.
4. **`IHttpClient::post` grew a bearer token.** The lobby's long poll is
   protected by the JWT, and the interface could not carry it.

**Decisions taken during execution (recorded here so the plan and the code agree)**

1. **cpr is built static** (the review of Task 1 found that cpr's
   `option(BUILD_SHARED_LIBS ON)` leaks into the cache and built the core as a shared
   library, which broke the plan's promise that the C ABI library is self-contained).
   `kf.sdk/cmake/FetchDeps.cmake` now scopes `BUILD_SHARED_LIBS OFF` around the fetch
   and restores the previous value right after it.
2. **`kf::Config` keeps `baseUrl` private** and offers `setBaseUrl()`, which re-derives
   every endpoint (the review of Task 1 found that a public `baseUrl` left the derived
   URLs stale). The seven endpoint URLs stay public: the client overrides single
   endpoints on purpose.
3. **The client's `cmake/AlignCprRuntime.cmake` also looks in the SDK's build tree**,
   because the SDK owns the fetch. The script keeps its "no cpr DLL → return" behaviour,
   so a static cpr cannot break the Windows build.

**Known gaps**

- The C ABI's callback form reports the frames only; the end of the stream is
  reported by the poll. Reporting it through `kf_sdk_error_callback` as well is a
  follow-up.
- The `.NET` bot (`kf.bot/`) keeps its own protocol implementation — a .NET
  process cannot link a C++ static library. The C ABI is the seam for a later
  migration.
