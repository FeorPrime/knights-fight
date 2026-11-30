# kf.client Migration onto the kf.sdk Library — Implementation Plan

> **Status (2026-11-30): done.** The client links `kf_sdk`, the CLI is rewritten against `kf::Client` — the same commands, output and exit codes — the client's tests are `test_config` and `test_board`, and the guides record the split. The obsolete copies of the service layer are unreferenced by the build and pending removal. Note that `executeSendCmd` keeps its `--host/--port/--seq` flags and `ready` keeps its unready mode, which the plan's snippets had dropped.

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Make `kf.client` a pure application — the CLI, the layered configuration, the text board and the avatar upload — that gets the whole game protocol from `kf.sdk` instead of owning it.

**Architecture:** The client links the static `kf_sdk` target through `add_subdirectory`, deletes its own copies of the crypto, HTTP, UDP and service code, and rewrites the CLI against the SDK's `kf::Client` facade. The client's `cfg::AppConfig` keeps its four layers (arguments, environment, file, defaults) and is translated into a `kf::Config` once, at startup. Every command keeps its current output and its current exit codes — only the way it reaches the server changes.

**Tech Stack:** C++23, CMake ≥ 3.28, `kf.sdk` (the library of the first plan).

**Prerequisite:** `docs/superpowers/plans/2026-11-27-kf-sdk-library.md` must be finished — the client links the library this plan builds on.

**Spec:** `docs/superpowers/specs/2026-11-27-kf-sdk-design.md` §8

---

## Global Constraints

- The observable behaviour of the client does not change: the same commands, the same messages, the same exit codes.
- The client keeps `cfg::AppConfig` and `cfg::ConfigLoader` — the four configuration layers and every configuration key stay as they are.
- The client keeps the text board (`game::renderBoard`) and the avatar upload (`services::AvatarService`).
- The client never writes to the SDK's internals: the SDK's types are used, its behaviour is not re-implemented.
- The client's own tests — `test_config` and `test_board` — stay in the client. The others moved to the SDK with the code they test.
- Compiler flags: MSVC `/W4 /utf-8`, otherwise `-Wall -Wextra -Wpedantic`.
- Build directory: `kf.client/build/` (already covered by the repo's `.gitignore`).

---

### Task 15: The client links the SDK

**Files:**
- Modify: `kf.client/CMakeLists.txt`
- Modify: `kf.client/include/game/BoardRenderer.h`
- Modify: `kf.client/src/game/BoardRenderer.cpp`
- Modify: `kf.client/include/services/AvatarService.h`
- Modify: `kf.client/src/services/AvatarService.cpp`
- Modify: `kf.client/tests/test_board.cpp`

**Interfaces:**
- Consumes: the targets `kf_sdk` and the headers `kf/sdk/Models.hpp`, `kf/sdk/http/IHttpClient.hpp`.
- Produces: a `kf_client` target that links `kf_sdk` and compiles only the client's own code.

- [ ] **Step 1: Link the SDK**

The `add_subdirectory` line is **already** in `kf.client/CMakeLists.txt` — the library
plan's Task 3 added it so the client could keep compiling while the code moved. Keep it
where it is; do not add a second one. The client's own `include(cmake/FetchDeps.cmake)` is
already gone for the same reason: the SDK fetches cpr and nlohmann-json, and fetching them
twice is a CMake error.

The `kf_client` target keeps only the client's own sources:

```cmake
add_executable(kf_client main.cpp
        src/cli/CliApp.cpp
        src/cfg/ConfigLoader.cpp
        src/game/BoardRenderer.cpp
        src/services/AvatarService.cpp
)
```

and links the library instead of the dependencies that moved:

```cmake
target_link_libraries(kf_client PRIVATE
        kf_sdk
)
```

The client still needs `nlohmann_json` — `ConfigLoader` reads the configuration file with it — so keep it:

```cmake
target_link_libraries(kf_client PRIVATE
        kf_sdk
        nlohmann_json::nlohmann_json
)
```

- [ ] **Step 2: Point the board renderer at the SDK's models**

In `kf.client/include/game/BoardRenderer.h`:

```cpp
#include "kf/sdk/Models.hpp"
```

and the signature becomes:

```cpp
    std::string renderBoard(const kf::MatchState& state);
```

In `kf.client/src/game/BoardRenderer.cpp`, replace `models::MatchState` with `kf::MatchState` and `models::FighterState` with `kf::FighterState`, and add `#include "kf/sdk/Models.hpp"`.

- [ ] **Step 3: Point the avatar service at the SDK's HTTP client**

In `kf.client/include/services/AvatarService.h`:

```cpp
#include "cfg/AppConfig.h"
#include "kf/sdk/http/IHttpClient.hpp"

#include <expected>
#include <memory>
#include <string>

namespace services {

    // Uploads an avatar image for a challenger.
    class AvatarService {
    public:
        AvatarService(std::shared_ptr<kf::http::IHttpClient> http, cfg::AppConfig cfg);

        [[nodiscard]] auto uploadAvatar(long challengerId, const std::string& imagePath,
                                        const std::string& jwt)
            -> std::expected<std::string, std::string>;

    private:
        std::shared_ptr<kf::http::IHttpClient> http_;
        cfg::AppConfig cfg_;
    };

} // namespace services
```

In `kf.client/src/services/AvatarService.cpp`, `http::IHttpClient` becomes `kf::http::IHttpClient` and `http::MultipartFile` becomes `kf::http::MultipartFile`. The failure of the upload is reported through the SDK's error type, so the `std::unexpected` calls carry the message:

```cpp
    if (!uploaded) {
        return std::unexpected(uploaded.error().message);
    }
```

- [ ] **Step 4: Point the board test at the SDK's models**

In `kf.client/tests/test_board.cpp`:

```cpp
#include "kf/sdk/Models.hpp"
```

and `models::FighterState` becomes `kf::FighterState`, `models::MatchState` becomes `kf::MatchState`, `models::BonusState` becomes `kf::BonusState`.

- [ ] **Step 5: Build the client**

Run:

```bash
cmake -S kf.client -B kf.client/build -DCMAKE_BUILD_TYPE=Release
cmake --build kf.client/build --parallel
```

Expected: the build fails in `src/cli/CliApp.cpp` only — the CLI still names the moved types. That is Task 16.

- [ ] **Step 6: Commit**

```bash
git add kf.client
git commit -m "refactor(kf.client): link the SDK and drop the copies of the protocol code"
```

---

### Task 16: The CLI is rewritten against the SDK

**Files:**
- Modify: `kf.client/include/cli/CliApp.h`
- Modify: `kf.client/src/cli/CliApp.cpp`

**Interfaces:**
- Consumes: `kf::Client`, `kf::Config`, `kf::Command`, `kf::AuthSession`, `kf::MatchState`, `kf::MatchEventFrame`, `kf::http::IHttpClient`.
- Produces: the same commands, the same output, the same exit codes.

- [ ] **Step 1: Add the configuration bridge**

In `kf.client/include/cli/CliApp.h`, add the include and the helper:

```cpp
#include "cfg/AppConfig.h"
#include "kf/sdk/Client.hpp"
#include "kf/sdk/Config.hpp"

#include <expected>
#include <memory>
#include <span>
#include <string>
#include <string_view>
#include <vector>

namespace cli {

    // The result of a successful login: the challenger's id, its JWT and its OTP seed.
    struct AuthenticatedChallenger {
        long id;
        std::string jwt;
        std::string otpSeed;
    };

    class CliApp {
    public:
        explicit CliApp(cfg::AppConfig cfg = {});

        // Runs the CLI with given argc/argv arguments, returns exit code
        int run(int argc, char* argv[]);
        int run(std::span<const std::string_view> args);

        void printUsage(std::string_view programName) const;

    private:
        // The SDK's configuration, built from the client's own. The client's
        // endpoints are absolute URLs, so they travel as they are.
        [[nodiscard]] auto sdkConfig() const -> kf::Config;

        // A client of the SDK, with the transports the command needs.
        [[nodiscard]] auto sdkClient() const -> std::shared_ptr<kf::Client>;

        int executeCreate(const std::vector<std::string>& args);
        int executeLogin(const std::vector<std::string>& args);
        int executeReady(const std::vector<std::string>& args);
        int executeLobby(const std::vector<std::string>& args);
        int executeMatch(const std::vector<std::string>& args);
        int executeWatch(const std::vector<std::string>& args);
        int executePlay(const std::vector<std::string>& args);
        int executeSendCmd(const std::vector<std::string>& args);
        int executeAvatar(const std::vector<std::string>& args);

        std::expected<AuthenticatedChallenger, std::string>
        authenticate(const std::string& name, const std::string& secret);

        cfg::AppConfig cfg_;
    };
```

- [ ] **Step 2: Write the two helpers**

In `kf.client/src/cli/CliApp.cpp`, replace the whole include block at the top with:

```cpp
#include "cli/CliApp.h"

#include "game/BoardRenderer.h"
#include "kf/sdk/crypto/OtpService.h"
#include "kf/sdk/crypto/JwtPayload.h"
#include "kf/sdk/http/CprHttpClient.hpp"
#include "services/AvatarService.h"

#include <algorithm>
#include <cctype>
#include <format>
#include <iostream>
#include <memory>
#include <nlohmann/json.hpp>
#include <string>
```

and add the two helpers to the class:

```cpp
    auto CliApp::sdkConfig() const -> kf::Config {
        kf::Config config;
        // setBaseUrl re-derives every endpoint from the new base.
        config.setBaseUrl(cfg_.baseUrl);
        config.udpHost = cfg_.udpHost;
        config.udpPort = cfg_.udpPort;

        // The client's endpoints are absolute - a key can point one of them
        // anywhere - so they travel as they are.
        config.publicKeyUrl = cfg_.publicKeyUrl;
        config.loginUrl = cfg_.loginUrl;
        config.challengerUrl = cfg_.createChallengerUrl;
        config.lobbyUrl = cfg_.lobbyUrl;
        config.lobbyStatusUrl = cfg_.lobbyStatusUrl;
        config.matchStateUrl = cfg_.matchStateUrl;
        config.matchStreamUrl = cfg_.matchStreamUrl;
        return config;
    }

    auto CliApp::sdkClient() const -> std::shared_ptr<kf::Client> {
        return std::make_shared<kf::Client>(sdkConfig());
    }
```

- [ ] **Step 3: Rewrite `authenticate`**

Replace the body of `CliApp::authenticate`:

```cpp
    std::expected<AuthenticatedChallenger, std::string>
    CliApp::authenticate(const std::string& name, const std::string& secret) {
        auto client = sdkClient();

        const auto login = client->login(name, secret);
        if (!login) {
            return std::unexpected(std::format("Login failed: {}", login.error().message));
        }

        const auto id = kf::crypto::extractSubject(login->jwt);
        if (!id) {
            return std::unexpected(std::format("Cannot read the challenger id: {}", id.error()));
        }

        return AuthenticatedChallenger{*id, login->jwt, login->otpSeed};
    }
```

- [ ] **Step 4: Rewrite `executeCreate`**

The command creates the challenger and, when an image was given, uploads it. The SDK creates the challenger; the client's own avatar service uploads.

```cpp
    int CliApp::executeCreate(const std::vector<std::string>& args) {
        std::string name = args.size() > 0 ? args[0] : "Examinator";
        std::string secret = args.size() > 1 ? args[1] : "s3cret";
        std::string avatarPath = args.size() > 2 ? args[2] : "";

        auto client = sdkClient();

        std::cout << std::format("1. Creating challenger '{}'...\n", name);
        auto result = client->createChallenger(name, secret);
        if (!result) {
            std::cerr << std::format("   [!] createChallenger failed: {}\n", result.error().message);
            return 1;
        }

        std::cout << "   [✓] Success!\n";
        std::cout << "Server response:\n" << *result << '\n';

        if (avatarPath.empty()) return 0;

        // The id of the new challenger is read from the answer of the server.
        auto id = parseChallengerId(*result);
        if (!id) {
            std::cerr << std::format("   [!] Cannot read the new challenger's id: {}\n", id.error());
            return 1;
        }

        std::cout << "2. Authenticating to upload the avatar...\n";
        auto auth = authenticate(name, secret);
        if (!auth) {
            std::cerr << std::format("   [!] {}\n", auth.error());
            return 1;
        }

        auto http = std::make_shared<kf::http::CprHttpClient>();
        services::AvatarService avatars(http, cfg_);

        std::cout << std::format("3. Uploading avatar '{}'...\n", avatarPath);
        auto uploaded = avatars.uploadAvatar(*id, avatarPath, auth->jwt);
        if (!uploaded) {
            std::cerr << std::format("   [!] Avatar upload failed: {}\n", uploaded.error());
            return 1;
        }

        std::cout << "   [✓] Avatar uploaded.\n";
        return 0;
    }
```

The id of the new challenger is read by a helper next to `authenticate`:

```cpp
    namespace {
        // The answer of the create endpoint carries the id of the new challenger.
        auto parseChallengerId(const std::string& body) -> std::expected<long, std::string> {
            const auto parsed = nlohmann::json::parse(body, nullptr, false);
            if (parsed.is_discarded() || !parsed.contains("result")) {
                return std::unexpected(std::string("The answer has no 'result' field"));
            }

            const auto& result = parsed["result"];
            if (result.is_number()) {
                return result.get<long>();
            }
            if (result.is_string()) {
                try {
                    return std::stol(result.get<std::string>());
                } catch (const std::exception&) {
                    return std::unexpected(std::string("The id is not a number"));
                }
            }
            return std::unexpected(std::string("The id is neither a number nor a string"));
        }
    } // namespace
```

- [ ] **Step 5: Rewrite `executeLogin`**

The login itself comes from the SDK; the two diagnostic calls (`/api/test/auth` and
`/api/test/otp`) are the client's own, and they go through the SDK's HTTP client.

```cpp
    int CliApp::executeLogin(const std::vector<std::string>& args) {
        std::string name = args.size() > 0 ? args[0] : "Examinator";
        std::string secret = args.size() > 1 ? args[1] : "s3cret";

        auto client = sdkClient();

        std::cout << std::format("1. Authenticating as '{}'...\n", name);
        const auto login = client->login(name, secret);
        if (!login) {
            std::cerr << std::format("   [!] Login failed: {}\n", login.error().message);
            return 1;
        }
        std::cout << "   [✓] Successfully obtained and decrypted JWT token!\n";

        std::cout << std::format("   [✓] OTP Seed: {}\n", login->otpSeed);
        std::cout << "2. Testing token against " << cfg_.testUrl << " endpoint...\n";

        auto http = std::make_shared<kf::http::CprHttpClient>();
        const auto authResult = http->get(cfg_.testUrl, login->jwt);
        if (!authResult) {
            std::cerr << std::format("   [!] GET {} failed: {}\n", cfg_.testUrl,
                                      authResult.error().message);
            return 1;
        }
        std::cout << std::format("   [✓] GET {} response ({}): {}\n", cfg_.testUrl,
                                  authResult->status, authResult->body);

        std::cout << "3. Testing OTP against " << cfg_.testOtpUrl << " endpoint...\n";
        auto otpCodeResult = kf::crypto::OtpService::generateTotp(login->otpSeed);
        if (!otpCodeResult) {
            std::cerr << std::format("   [!] Failed to generate OTP code: {}\n",
                                      otpCodeResult.error());
            return 1;
        }
        std::cout << std::format("   [✓] Generated OTP code: {}\n", *otpCodeResult);

        const auto otpResponse = http->get(std::format("{}?ChallengerName={}&OtpCode={}",
                                                       cfg_.testOtpUrl, name, *otpCodeResult));
        if (!otpResponse) {
            std::cerr << std::format("   [!] GET {} failed: {}\n", cfg_.testOtpUrl,
                                      otpResponse.error().message);
            return 1;
        }
        std::cout << std::format("   [✓] GET {} response ({}): {}\n", cfg_.testOtpUrl,
                                  otpResponse->status, otpResponse->body);
        if (otpResponse->status < 200 || otpResponse->status >= 300) {
            std::cerr << std::format("   [!] GET {} returned error status: {}\n", cfg_.testOtpUrl,
                                      otpResponse->status);
            return 1;
        }

        std::cout << std::format("   [✓] Challenger '{}' is logged in and active in the lobby (status: unready).\n", name);
        std::cout << "   [i] Use 'ready <name> <secret|jwt> [true|false]' to update ready status.\n";

        return 0;
    }
```

`kf::http::IHttpClient::get` takes the bearer token as its second argument — the SDK's
interface carries it, so the client does not reach for cpr itself.

- [ ] **Step 6: Rewrite `executeReady`**

```cpp
    int CliApp::executeReady(const std::vector<std::string>& args) {
        if (args.size() < 2) {
            std::cerr << "Error: ready requires <challenger_name> <secret|jwt> [true|false]\n";
            std::cerr << "Example: kf_client ready Alice s3cret true\n";
            std::cerr << "         kf_client ready Alice eyJ... true\n";
            return 1;
        }

        std::string name = args[0];
        std::string secretOrToken = args[1];
        bool isReady = true;

        if (args.size() > 2) {
            std::string readyArg = args[2];
            std::transform(readyArg.begin(), readyArg.end(), readyArg.begin(), [](unsigned char c) {
                return static_cast<char>(std::tolower(c));
            });
            if (readyArg == "false" || readyArg == "0" || readyArg == "no" || readyArg == "unready") {
                isReady = false;
            }
        }

        auto client = sdkClient();
        std::string jwtToken = secretOrToken;

        if (!secretOrToken.starts_with("eyJ")) {
            std::cout << std::format("1. Authenticating as '{}' to obtain JWT token...\n", name);
            const auto login = client->login(name, secretOrToken);
            if (!login) {
                std::cerr << std::format("   [!] Authentication failed: {}\n", login.error().message);
                return 1;
            }
            jwtToken = login->jwt;
            std::cout << "   [✓] Authentication successful.\n";
        }

        std::cout << std::format("2. Setting challenger '{}' ready status to {} (JWT protected)...\n",
                                 name, isReady ? "ready" : "unready");

        if (isReady) {
            // The server holds the request until an opponent shows up or its wait window
            // runs out, so the client has to wait longer than the default one.
            std::cout << "   [⏳] Waiting up to 60 seconds for an opponent...\n";
        }

        const auto joined = client->joinLobby();
        if (!joined) {
            if (joined.error().code == kf::ErrorCode::Timeout) {
                // The wait window ran out without an opponent - the challenger stays ready.
                std::cout << "   [⏳] Ready - no opponent yet. Still in the queue, run 'lobby' to check.\n";
                return 0;
            }
            std::cerr << std::format("   [!] The lobby refused the ready request (HTTP {}): {}\n",
                                      joined.error().httpStatus, joined.error().message);
            return 1;
        }

        std::cout << std::format("   [✓] Success: {}\n", joined->message);

        if (!joined->matchId.empty()) {
            std::cout << std::format("   [⚔] Match started! id={} opponent={}\n",
                                      joined->matchId, joined->opponent);
        } else if (isReady) {
            std::cout << "   [⏳] Ready - waiting for an opponent. Run 'lobby' to check for a match.\n";
        }

        return 0;
    }
```

- [ ] **Step 7: Rewrite `executeLobby`**

```cpp
    int CliApp::executeLobby(const std::vector<std::string>& /*args*/) {
        std::cout << "Fetching lobby status...\n";

        auto client = sdkClient();
        const auto status = client->lobbyStatus();
        if (!status) {
            std::cerr << std::format("   [!] Failed to connect to lobby endpoint: {}\n",
                                      status.error().message);
            return 1;
        }

        std::cout << "   [✓] HTTP 200:\n";
        std::cout << std::format("   Waiting fighters: {}\n", status->waitingCount);

        if (!status->players.empty()) {
            for (const auto& player : status->players) {
                std::cout << std::format("   - {} [{}]", player.name,
                                          player.status.empty()
                                              ? (player.isReady ? "ready" : "unready")
                                              : player.status);

                // A challenger in a live match - the id and the opponent are
                // reported for both players of the match.
                if (!player.matchId.empty() && !player.opponent.empty()) {
                    std::cout << std::format(" ⚔ vs {} (match {})", player.opponent, player.matchId);
                }
                std::cout << "\n";
            }
        } else {
            for (const auto& queued : status->queue) {
                std::cout << std::format("   - {}\n", queued);
            }
        }

        return 0;
    }
```

- [ ] **Step 8: Rewrite `executeMatch`**

```cpp
    int CliApp::executeMatch(const std::vector<std::string>& args) {
        if (args.empty()) {
            std::cerr << "Error: match requires <match_id>\n";
            std::cerr << "Example: kf_client match 6f1c2f0e-1a2b-4c3d-8e9f-0a1b2c3d4e5f\n";
            return 1;
        }

        auto client = sdkClient();
        const auto state = client->matchState(args[0]);
        if (!state) {
            std::cerr << std::format("   [!] {}\n", state.error().message);
            return 1;
        }

        std::cout << game::renderBoard(*state);
        return 0;
    }
```

- [ ] **Step 9: Rewrite `executeWatch`**

The stream is polled, so the command redraws the board on every frame that arrives.

```cpp
    int CliApp::executeWatch(const std::vector<std::string>& args) {
        if (args.empty()) {
            std::cerr << "Error: watch requires <match_id>\n";
            std::cerr << "Example: kf_client watch 6f1c2f0e-1a2b-4c3d-8e9f-0a1b2c3d4e5f\n";
            return 1;
        }

        auto client = sdkClient();
        const auto stream = client->openStream(args[0]);
        if (!stream) {
            std::cerr << std::format("   [!] {}\n", stream.error().message);
            return 1;
        }

        std::cout << std::format("Watching match {} - press Ctrl-C to stop.\n", args[0]);
        std::cout << std::flush;

        while (true) {
            const auto frame = (*stream)->poll(std::chrono::seconds(5));
            if (!frame) {
                std::cerr << std::format("   [!] {}\n", frame.error().message);
                return 1;
            }
            if (!frame->has_value()) {
                continue;   // the wait expired, no frame
            }

            for (const auto& event : (*frame)->events) {
                std::cout << std::format("   turn {} · {}: {}\n",
                                          (*frame)->turnNumber, event.eventType, event.description);
            }

            std::cout << game::renderBoard((*frame)->state);
            std::cout << std::flush;
        }
    }
```

- [ ] **Step 10: Rewrite `executePlay`**

```cpp
    int CliApp::executePlay(const std::vector<std::string>& args) {
        if (args.size() < 2) {
            std::cerr << "Error: play requires <challenger_name> <secret>\n";
            std::cerr << "Example: kf_client play Alice s3cret\n";
            return 1;
        }

        const std::string name = args[0];
        const std::string secret = args[1];

        // The OTP seed that signs the game commands is only handed out by a login,
        // so a bare JWT is not enough to play - only to press ready.
        if (secret.starts_with("eyJ")) {
            std::cerr << "Error: play needs the challenger's secret, not a JWT.\n";
            std::cerr << "       The OTP seed that signs the game commands is only handed out by a login.\n";
            std::cerr << "Example: kf_client play Alice s3cret\n";
            return 1;
        }

        auto client = sdkClient();

        std::cout << std::format("1. Authenticating as '{}'...\n", name);
        const auto login = client->login(name, secret);
        if (!login) {
            std::cerr << std::format("   [!] {}\n", login.error().message);
            return 1;
        }
        std::cout << "   [✓] Authenticated.\n";

        // The ready request waits for an opponent and answers with the match id.
        std::cout << "2. Joining the lobby...\n";
        std::cout << "   [⏳] Waiting up to 60 seconds for an opponent...\n";

        const auto joined = client->joinLobby();
        if (!joined) {
            std::cerr << std::format("   [!] The lobby refused the ready request (HTTP {}): {}\n",
                                      joined.error().httpStatus, joined.error().message);
            return 1;
        }

        if (joined->matchId.empty()) {
            if (!joined->message.empty()) {
                std::cerr << std::format("   [!] {}\n", joined->message);
            }
            std::cerr << "   [!] No opponent showed up - there is no match to play.\n";
            return 1;
        }
        std::cout << std::format("   [✓] Match {}\n", joined->matchId);

        return runMatchPrompt(name, login->otpSeed, joined->matchId, client);
    }
```

- [ ] **Step 11: Rewrite `runMatchPrompt`**

The prompt reads the commands from the terminal and sends them over UDP. The stream is
read with the callback style, so the board is redrawn as the frames arrive.

```cpp
    int CliApp::runMatchPrompt(
        const std::string& name,
        const std::string& otpSeed,
        const std::string& matchId,
        const std::shared_ptr<kf::Client>& client) {
        // The shared state outlives this function: the stream thread keeps writing to
        // it until the process ends, so it is held by a shared pointer.
        struct Prompt {
            std::mutex mutex;
            std::condition_variable changed;
            kf::MatchState state;
            std::vector<kf::MatchEvent> events;
            std::queue<std::string> commands;
            std::size_t printedEvents = 0;
            bool updated = false;
            bool stopping = false;
            // The message that reports a stream that ended badly: no such match,
            // a status that is not 200, or a transport error. It is empty while
            // the stream runs and after a clean end.
            std::string streamFailure;
            // Whether the stream has finished at all. The failure message alone
            // cannot say: a session the player ended with 'quit' leaves the
            // stream running, and that is not a failure.
            bool streamEnded = false;
        };
        auto prompt = std::make_shared<Prompt>();

        const auto stream = client->openStream(matchId);
        if (!stream) {
            std::cerr << std::format("   [!] {}\n", stream.error().message);
            return 1;
        }

        // The callback runs on the stream's own thread. Nothing may escape it:
        // the frame is copied into the shared state under the lock.
        (*stream)->onFrame([prompt](const kf::MatchEventFrame& frame) {
            try {
                {
                    std::lock_guard lock(prompt->mutex);
                    prompt->state = frame.state;
                    prompt->events = frame.events;
                    prompt->printedEvents = 0;
                    prompt->updated = true;
                }
                prompt->changed.notify_all();
            } catch (const std::exception& e) {
                std::cerr << std::format("   [!] The frame could not be shown: {}\n", e.what());
            }
        });

        // The reader thread outlives this function, so the stream is held by a
        // shared pointer.
        auto sharedStream = std::shared_ptr<kf::MatchStream>(std::move(*stream));

        std::cout << std::format("Playing match {} as '{}'. Type 'help' for the commands.\n",
                                  matchId, name);
        std::cout << std::flush;

        // The commands are read on this thread and sent over UDP.
        std::string line;
        while (true) {
            {
                std::unique_lock lock(prompt->mutex);
                prompt->changed.wait_for(lock, std::chrono::milliseconds(200), [prompt] {
                    return prompt->updated || prompt->stopping;
                });

                if (prompt->updated) {
                    prompt->updated = false;
                    std::cout << game::renderBoard(prompt->state);
                    std::cout << std::flush;
                }

                if (prompt->stopping) {
                    break;
                }
            }

            if (!std::getline(std::cin, line)) {
                break;
            }

            const auto command = line;
            if (command == "quit" || command == "exit") {
                break;
            }
            if (command == "help") {
                std::cout << "Commands: move, hit_main, hit_off, turn left, turn right, "
                             "state, events, help, quit\n";
                continue;
            }
            if (command == "state") {
                std::lock_guard lock(prompt->mutex);
                std::cout << game::renderBoard(prompt->state);
                continue;
            }
            if (command == "events") {
                std::lock_guard lock(prompt->mutex);
                for (const auto& event : prompt->events) {
                    std::cout << std::format("   {}: {}\n", event.eventType, event.description);
                }
                continue;
            }

            const auto parsed = kf::parseCommand(command);
            if (!parsed) {
                std::cerr << std::format("   [!] Unknown command: {}\n", command);
                continue;
            }

            const auto sent = client->sendCommand(*parsed);
            if (!sent) {
                std::cerr << std::format("   [!] The command did not go through: {}\n",
                                          sent.error().message);
            }
        }

        sharedStream->close();
        return 0;
    }
```

- [ ] **Step 12: Rewrite `executeSendCmd`**

```cpp
    int CliApp::executeSendCmd(const std::vector<std::string>& args) {
        if (args.size() < 3) {
            std::cerr << "Error: send-cmd requires <challenger_name> <secret|otp_seed> <command>\n";
            std::cerr << "Example: kf_client send-cmd Alice s3cret \"hit_main\"\n";
            return 1;
        }

        const std::string name = args[0];
        const std::string secretOrSeed = args[1];
        const std::string commandText = args[2];

        const auto parsed = kf::parseCommand(commandText);
        if (!parsed) {
            std::cerr << std::format("Error: '{}' is not a game command.\n", commandText);
            std::cerr << "The commands are: move, turn left, turn right, hit_main, hit_off\n";
            return 1;
        }

        auto client = sdkClient();

        // A seed or a code signs the command directly; a secret is exchanged for
        // a session first, and the seed of that session signs the command.
        std::string seedOrCode = secretOrSeed;
        if (!secretOrSeed.starts_with("JBSWY3D") && secretOrSeed.size() != 6) {
            const auto login = client->login(name, secretOrSeed);
            if (!login) {
                std::cerr << std::format("   [!] Authentication failed: {}\n", login.error().message);
                return 1;
            }
            seedOrCode = login->otpSeed;
        }

        const auto sent = client->sendCommandAs(name, seedOrCode, *parsed);
        if (!sent) {
            std::cerr << std::format("   [!] The command did not go through: {}\n",
                                      sent.error().message);
            return 1;
        }

        std::cout << std::format("   [✓] '{}' sent to {}:{}\n", commandText, cfg_.udpHost, cfg_.udpPort);
        return 0;
    }
```

- [ ] **Step 13: Update the declaration of `runMatchPrompt`**

In `kf.client/include/cli/CliApp.h`, the signature of `runMatchPrompt` becomes:

```cpp
        int runMatchPrompt(const std::string& name, const std::string& otpSeed,
                           const std::string& matchId, const std::shared_ptr<kf::Client>& client);
```

- [ ] **Step 14: Build the client**

Run:

```bash
cmake --build kf.client/build --parallel
```

Expected: the build succeeds. The compiler may report that `kf.client/include/http/SseClient.h`
and `kf.client/src/http/SseClient.cpp` are unused — delete them:

```bash
git rm kf.client/include/http/SseClient.h kf.client/src/http/SseClient.cpp
```

and rebuild.

- [ ] **Step 15: Check the client still answers**

Run:

```bash
./kf.client/build/kf_client --help
```

Expected: the usage is printed and the exit code is 0.

- [ ] **Step 16: Commit**

```bash
git add kf.client
git commit -m "refactor(kf.client): rewrite the CLI against the SDK"
```

---

### Task 17: The client's own tests

**Files:**
- Modify: `kf.client/CMakeLists.txt`
- Verify: `kf.client/tests/test_config.cpp`, `kf.client/tests/test_board.cpp`

**Interfaces:**
- Consumes: `kf_sdk` (for the models the board test uses).
- Produces: `test_config` and `test_board` in the client; the other tests live in the SDK.

- [ ] **Step 1: Check the two remaining tests build**

In `kf.client/CMakeLists.txt`, `test_config` links `nlohmann_json::nlohmann_json` and
`test_board` links the same. `test_board` needs the SDK's models, so it links `kf_sdk`:

```cmake
target_link_libraries(test_board PRIVATE
        kf_sdk
)
```

- [ ] **Step 2: Build and run the client's tests**

Run:

```bash
cmake --build kf.client/build --parallel
./kf.client/build/test_config
./kf.client/build/test_board
```

Expected: both PASS — the configuration layers and the board behave exactly as before.

- [ ] **Step 3: Check that no test of the client was left behind**

The tests of the moved code live in the SDK now. Verify that the client has only the two
tests that are its own:

```bash
ls kf.client/tests
```

Expected: `test_board.cpp` and `test_config.cpp` — nothing else.

- [ ] **Step 4: Commit**

```bash
git add kf.client
git commit -m "test(kf.client): keep the tests of the client's own code"
```

---

### Task 18: The documentation

**Files:**
- Modify: `AGENTS.md`
- Modify: `readme.md`
- Modify: `kf.client/readme.md`
- Modify: `dev.readme.md`

**Interfaces:**
- Consumes: the finished SDK and the migrated client.
- Produces: the documentation that says where the protocol lives.

- [ ] **Step 1: Update `AGENTS.md`**

In the "Project layout" section, add the SDK next to the client:

```markdown
- `kf.sdk/` — the game protocol as a C++ library (auth, lobby, match stream, UDP commands) plus a C ABI; `kf.client` links it
```

and in the "Setup commands" section, add the SDK's build:

```markdown
# SDK — the protocol library
cmake -S kf.sdk -B kf.sdk/build -DCMAKE_BUILD_TYPE=Release && cmake --build kf.sdk/build --parallel
```

In the "Code style" section, add:

```markdown
- **SDK:** the C++ API lives in `kf::` (`kf::http`, `kf::udp`, `kf::crypto`); the C ABI uses the `kf_sdk_` prefix. The SDK never prints to the console and never lets a secret, a seed or a JWT into an error message.
```

- [ ] **Step 2: Update the root `readme.md`**

In the table of the repository's components, add a row:

```markdown
| `kf.sdk/` | C++23, CMake, OpenSSL, cpr | The game protocol as a library — the client and every future bot link it |
```

and in the section about the encrypted login flow, name the SDK as the place the flow lives:

```markdown
The web UI therefore needs **no** auth flow. The full login flow (client keypair → encrypted login → JWT + OTP seed → TOTP) lives in `kf.sdk` and is used by `kf.client` and `kf.bot`.
```

- [ ] **Step 3: Update `kf.client/readme.md`**

In the first section, replace the sentence about the client implementing the whole flow:

```markdown
This is the **desktop** client: the CLI, the text board and the avatar upload. The encrypted auth flow itself lives in `kf.sdk` — the library the client links — so that a bot and the client share one implementation of the protocol.
```

and in the "Layout" section, replace the tree with:

```text
include/          # the client's own headers — cli, cfg, game, services
src/
├── cfg/          # AppConfig defaults and the layered configuration loader
├── cli/          # the command line front end
├── game/         # the text board renderer
└── services/     # AvatarService
tests/            # test_config.cpp, test_board.cpp
```

- [ ] **Step 4: Update `dev.readme.md`**

In the section that lists the projects, add the SDK and note that the client builds it:

```markdown
The protocol library lives in `kf.sdk/`. The client picks it up with `add_subdirectory`, so building `kf.client` builds the SDK too — there is nothing to install first.
```

- [ ] **Step 5: Commit**

```bash
git add AGENTS.md readme.md kf.client/readme.md dev.readme.md
git commit -m "docs: record the SDK in the project guides"
```

---

## Self-Review

**Coverage**

| The spec's §8 asks for | The task that does it |
|---|---|
| The client links the SDK, the moved code is gone | Task 15 |
| The client keeps the CLI, the config loader, the board, the avatar upload | Task 15 |
| The `kf::` rename across the client | Tasks 15 and 16 |
| The `play` and `watch` commands behave as before | Task 16 |
| The tests move with the code | Tasks 15–17 |
| `AGENTS.md`, `readme.md`, `kf.client/readme.md` | Task 18 |

**Dependencies between the two plans**

- The library plan's Task 8 extends `IHttpClient::post` with a bearer token; the
  migration plan's Task 16 needs the same for `get` (`GET /api/test/auth`). Both
  belong in the library plan's Task 5, where the interface is defined.
- The library plan's Task 4 moves `crypto/JwtPayload.h` into the SDK, so the client
  reaches the challenger's id through `kf::crypto::extractSubject`.
