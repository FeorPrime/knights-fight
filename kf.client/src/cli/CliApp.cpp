#include "cli/CliApp.h"

#include "game/BoardRenderer.h"
#include "kf/sdk/crypto/JwtPayload.h"
#include "kf/sdk/crypto/OtpService.h"
#include "kf/sdk/http/CprHttpClient.hpp"
#include "services/AvatarService.h"

#include <algorithm>
#include <cctype>
#include <chrono>
#include <condition_variable>
#include <cstdio>
#include <cstdlib>
#include <format>
#include <iostream>
#include <memory>
#include <mutex>
#include <queue>
#include <string>
#include <thread>

namespace cli {

    namespace {
        // How many events the interactive prompt keeps in memory. The oldest ones
        // are dropped when the list grows over it.
        constexpr std::size_t MAX_PROMPT_EVENTS = 50;

        auto isSixDigits(const std::string& text) -> bool {
            return text.size() == 6 && std::all_of(text.begin(), text.end(), [](unsigned char c) {
                return std::isdigit(c) != 0;
            });
        }
    } // namespace

    CliApp::CliApp(cfg::AppConfig cfg)
        : cfg_(std::move(cfg)) {}

    void CliApp::printUsage(std::string_view programName) const {
        std::cerr << std::format("Usage: {} <command> [options/arguments]\n\n", programName);
        std::cerr << "Commands:\n";
        std::cerr << "  create   [name] [secret] [image_file]        Create a new challenger, optionally with an avatar\n";
        std::cerr << "  avatar   <name> <secret> <image_file>        Replace a challenger's avatar (PNG or JPG)\n";
        std::cerr << "  login    [name] [secret]                     Authenticate and test protected endpoints\n";
        std::cerr << "  ready    <name> <secret|jwt> [true|false]    Set challenger ready status in lobby (JWT protected)\n";
        std::cerr << "  lobby                                        View current lobby status and fighters\n";
        std::cerr << "  match   <match_id>                            Show a match's board and fighters once\n";
        std::cerr << "  watch   <match_id>                            Follow a match's event stream\n";
        std::cerr << "  play    <name> <secret>                      Join the lobby and play from an interactive prompt\n";
        std::cerr << "  send-cmd <name> <secret|otp_seed> <command>  Send a game command UDP packet\n";
        std::cerr << "           [--host <host>] [--port <port>] [--seq <number>]\n\n";
        std::cerr << "Game commands (case-insensitive):\n";
        std::cerr << "  move\n";
        std::cerr << "  turn left | turn right\n";
        std::cerr << "  hit_main | hit_off\n\n";
        std::cerr << "Configuration, highest precedence first:\n";
        std::cerr << "  1. Arguments: --base-url <url> --udp-host <host> --udp-port <port> --config <file>,\n";
        std::cerr << "     one per endpoint too (--login-url, --test-url, --challenger-avatar-url, ...).\n";
        std::cerr << "     Works with any command, before or after it.\n";
        std::cerr << "  2. Environment: KF_CLIENT_<KEY> for the same keys (KF_CLIENT_BASE_URL, KF_CLIENT_UDP_PORT).\n";
        std::cerr << "  3. Configuration file: a JSON object of the same keys, read from --config, from\n";
        std::cerr << "     KF_CLIENT_CONFIG, or from kf_client.config.json in the working directory.\n";
        std::cerr << "  4. Defaults: the local development addresses - http://localhost:5000/api, 127.0.0.1:5050.\n\n";
        std::cerr << "Examples:\n";
        std::cerr << std::format("  {} create Alice s3cret\n", programName);
        std::cerr << std::format("  {} create Alice s3cret ./my-avatar.png\n", programName);
        std::cerr << std::format("  {} avatar Alice s3cret ./my-avatar.png\n", programName);
        std::cerr << std::format("  {} login Alice s3cret\n", programName);
        std::cerr << std::format("  {} ready Alice s3cret true\n", programName);
        std::cerr << std::format("  {} lobby\n", programName);
        std::cerr << std::format("  {} match 6f1c2f0e-1a2b-4c3d-8e9f-0a1b2c3d4e5f\n", programName);
        std::cerr << std::format("  {} watch 6f1c2f0e-1a2b-4c3d-8e9f-0a1b2c3d4e5f\n", programName);
        std::cerr << std::format("  {} play Alice s3cret\n", programName);
        std::cerr << std::format("  {} send-cmd Alice s3cret \"hit_main\"\n", programName);
        std::cerr << std::format("  {} send-cmd Alice JBSWY3DPEHPK3PXP \"turn right\" --port 5050\n", programName);
        std::cerr << std::format("  {} lobby --base-url http://10.0.0.2:5000/api\n", programName);
    }

    int CliApp::run(int argc, char* argv[]) {
        if (argc < 2) {
            printUsage(argv[0]);
            return 1;
        }

        std::vector<std::string_view> args;
        args.reserve(argc);
        for (int i = 0; i < argc; ++i) {
            args.emplace_back(argv[i]);
        }

        return run(std::span<const std::string_view>{args});
    }

    int CliApp::run(std::span<const std::string_view> args) {
        if (args.size() < 2) {
            printUsage(args.empty() ? "kf_client" : args[0]);
            return 1;
        }

        std::string_view command = args[1];
        if (command == "-h" || command == "--help" || command == "help") {
            printUsage(args[0]);
            return 0;
        }

        std::vector<std::string> cmdArgs;
        cmdArgs.reserve(args.size() - 2);
        for (size_t i = 2; i < args.size(); ++i) {
            cmdArgs.emplace_back(args[i]);
        }

        if (command == "create") {
            return executeCreate(cmdArgs);
        }
        if (command == "avatar") {
            return executeAvatar(cmdArgs);
        }
        if (command == "login") {
            return executeLogin(cmdArgs);
        }
        if (command == "ready") {
            return executeReady(cmdArgs);
        }
        if (command == "lobby" || command == "lobby-status") {
            return executeLobby(cmdArgs);
        }
        if (command == "match") {
            return executeMatch(cmdArgs);
        }
        if (command == "watch") {
            return executeWatch(cmdArgs);
        }
        if (command == "play") {
            return executePlay(cmdArgs);
        }
        if (command == "send-cmd" || command == "cmd" || command == "udp") {
            return executeSendCmd(cmdArgs);
        }

        std::cerr << std::format("Unknown command: '{}'\n\n", command);
        printUsage(args[0]);
        return 1;
    }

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

    std::expected<AuthenticatedChallenger, std::string>
    CliApp::authenticate(const std::string& name, const std::string& secret) {
        auto client = sdkClient();

        const auto login = client->login(name, secret);
        if (!login) {
            return std::unexpected(std::format("Login failed: {}", login.error().message));
        }

        const auto id = kf::crypto::extractSubject(login->jwt);
        if (!id) {
            return std::unexpected(std::format("Cannot read the challenger id: {}", id.error().message));
        }

        return AuthenticatedChallenger{*id, login->jwt, login->otpSeed};
    }

    int CliApp::executeAvatar(const std::vector<std::string>& args) {
        std::string name = args.size() > 0 ? args[0] : "Examinator";
        std::string secret = args.size() > 1 ? args[1] : "s3cret";
        std::string avatarPath = args.size() > 2 ? args[2] : "";

        if (avatarPath.empty()) {
            std::cerr << "Error: avatar requires <name> <secret> <image_file>\n";
            std::cerr << "Example: kf_client avatar Alice s3cret ./my-avatar.png\n";
            return 1;
        }

        std::cout << "1. Authenticating as '" << name << "'...\n";
        auto auth = authenticate(name, secret);
        if (!auth) {
            std::cerr << std::format("   [!] {}\n", auth.error());
            return 1;
        }
        std::cout << "   [✓] Authenticated.\n";

        auto http = std::make_shared<kf::http::CprHttpClient>();
        services::AvatarService avatars(http, cfg_);

        std::cout << std::format("2. Uploading avatar '{}'...\n", avatarPath);
        auto uploaded = avatars.uploadAvatar(auth->id, avatarPath, auth->jwt);
        if (!uploaded) {
            std::cerr << std::format("   [!] Avatar upload failed: {}\n", uploaded.error());
            return 1;
        }

        std::cout << "   [✓] Avatar uploaded.\n";
        std::cout << "Server response:\n" << uploaded.value() << '\n';
        return 0;
    }

    int CliApp::executeCreate(const std::vector<std::string>& args) {
        std::string name = args.size() > 0 ? args[0] : "Examinator";
        std::string secret = args.size() > 1 ? args[1] : "s3cret";
        std::string avatarPath = args.size() > 2 ? args[2] : "";

        auto client = sdkClient();

        std::cout << std::format("1. Creating challenger '{}'...\n", name);
        const auto created = client->createChallenger(name, secret);
        if (!created) {
            std::cerr << std::format("   [!] createChallenger failed: {}\n", created.error().message);
            return 1;
        }

        std::cout << "   [✓] Success!\n";
        std::cout << std::format("Server response: challenger id {}\n", *created);

        if (avatarPath.empty()) return 0;

        long id = 0;
        try {
            id = std::stol(*created);
        } catch (const std::exception&) {
            std::cerr << std::format("   [!] Cannot read the new challenger's id: '{}'\n", *created);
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
        auto uploaded = avatars.uploadAvatar(id, avatarPath, auth->jwt);
        if (!uploaded) {
            std::cerr << std::format("   [!] Avatar upload failed: {}\n", uploaded.error());
            return 1;
        }

        std::cout << "   [✓] Avatar uploaded.\n";
        return 0;
    }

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
        std::cout << std::format("   [✓] UDP Host: {}\n", login->udpHost);

        auto http = std::make_shared<kf::http::CprHttpClient>();

        std::cout << std::format("2. Testing token against {} endpoint...\n", cfg_.testUrl);
        const auto authResult = http->get(cfg_.testUrl, login->jwt);
        if (!authResult) {
            std::cerr << std::format("   [!] GET {} failed: {}\n", cfg_.testUrl,
                                     authResult.error().message);
            return 1;
        }
        std::cout << std::format("   [✓] GET {} response ({}): {}\n", cfg_.testUrl,
                                 authResult->status, authResult->body);

        std::cout << std::format("3. Testing OTP against {} endpoint...\n", cfg_.testOtpUrl);
        const auto otpCode = kf::crypto::OtpService::generateTotp(login->otpSeed);
        if (!otpCode) {
            std::cerr << std::format("   [!] Failed to generate OTP code: {}\n", otpCode.error().message);
            return 1;
        }
        std::cout << std::format("   [✓] Generated OTP code: {}\n", *otpCode);

        const auto otpResponse = http->get(std::format("{}?ChallengerName={}&OtpCode={}",
                                                       cfg_.testOtpUrl, name, *otpCode),
                                           {});
        if (!otpResponse) {
            std::cerr << std::format("   [!] GET {} failed: {}\n", cfg_.testOtpUrl,
                                     otpResponse.error().message);
            return 1;
        }
        std::cout << std::format("   [✓] GET {} response ({}): {}\n", cfg_.testOtpUrl,
                                 otpResponse->status, otpResponse->body);
        if (otpResponse->status < 200 || otpResponse->status >= 300) {
            std::cerr << std::format("   [!] GET {} returned error status: {}\n",
                                     cfg_.testOtpUrl, otpResponse->status);
            return 1;
        }

        std::cout << std::format("   [✓] Challenger '{}' is logged in and active in the lobby (status: unready).\n", name);
        std::cout << "   [i] Use 'ready <name> <secret|jwt> [true|false]' to update ready status.\n";

        return 0;
    }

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

        const auto report = [&](const kf::Result<kf::LobbyJoin>& joined) -> int {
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
        };

        std::cout << std::format("1. Setting challenger '{}' ready status to {} (JWT protected)...\n",
                                 name, isReady ? "ready" : "unready");

        if (secretOrToken.starts_with("eyJ")) {
            // The token is the caller - no login needed to press ready.
            if (isReady) {
                std::cout << "   [⏳] Waiting up to 60 seconds for an opponent...\n";
            }
            return report(client->joinLobbyWithToken(secretOrToken, isReady));
        }

        std::cout << std::format("   [i] Authenticating as '{}' to obtain the JWT token...\n", name);
        const auto login = client->login(name, secretOrToken);
        if (!login) {
            std::cerr << std::format("   [!] Authentication failed: {}\n", login.error().message);
            return 1;
        }
        std::cout << "   [✓] Authentication successful.\n";

        if (isReady) {
            std::cout << "   [⏳] Waiting up to 60 seconds for an opponent...\n";
        }
        return report(client->joinLobby(isReady));
    }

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

    int CliApp::executeWatch(const std::vector<std::string>& args) {
        if (args.empty()) {
            std::cerr << "Error: watch requires <match_id>\n";
            std::cerr << "Example: kf_client watch 6f1c2f0e-1a2b-4c3d-8e9f-0a1b2c3d4e5f\n";
            return 1;
        }

        auto client = sdkClient();
        auto opened = client->openStream(args[0]);
        if (!opened) {
            std::cerr << std::format("   [!] {}\n", opened.error().message);
            return 1;
        }
        auto stream = std::move(*opened);

        stream->onFrame([](const kf::MatchEventFrame& frame) {
            for (const auto& event : frame.events) {
                std::cout << std::format("   turn {} · {}: {}\n",
                                         frame.turnNumber, event.eventType, event.description);
            }

            std::cout << game::renderBoard(frame.state);
            std::cout << std::flush;
        });

        std::cout << std::format("Watching match {} - press Ctrl-C to stop.\n", args[0]);
        std::cout << std::flush;

        while (true) {
            const auto polled = stream->poll(std::chrono::seconds(5));
            if (!polled) {
                std::cerr << std::format("   [!] {}\n", polled.error().message);
                return 1;
            }
            if (stream->finished()) {
                return 0;
            }
        }
    }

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

        return runMatchPrompt(name, joined->matchId, client);
    }

    int CliApp::runMatchPrompt(
        const std::string& name,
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
            // Whether the stream has finished at all.
            bool streamEnded = false;
        };
        auto prompt = std::make_shared<Prompt>();

        auto opened = client->openStream(matchId);
        if (!opened) {
            std::cerr << std::format("   [!] {}\n", opened.error().message);
            return 1;
        }
        // The reader thread outlives this function, so the stream is held by a
        // shared pointer.
        auto stream = std::shared_ptr<kf::MatchStream>(std::move(*opened));

        // The callback runs on the stream's own thread. Nothing may escape it:
        // the frame is copied into the shared state under the lock.
        stream->onFrame([prompt](const kf::MatchEventFrame& frame) {
            try {
                {
                    std::lock_guard lock(prompt->mutex);
                    if (prompt->stopping) return;

                    prompt->state = frame.state;
                    for (const auto& event : frame.events) {
                        prompt->events.push_back(event);
                    }
                    if (prompt->events.size() > MAX_PROMPT_EVENTS) {
                        const auto excess = prompt->events.size() - MAX_PROMPT_EVENTS;
                        prompt->events.erase(
                            prompt->events.begin(),
                            prompt->events.begin() + static_cast<std::ptrdiff_t>(excess));

                        // The counter counts events, and the list just lost its oldest
                        // ones - without this the new events would never be printed.
                        prompt->printedEvents = prompt->printedEvents > excess
                            ? prompt->printedEvents - excess
                            : 0;
                    }
                    prompt->updated = true;
                }
                prompt->changed.notify_all();
            } catch (const std::exception& e) {
                std::cerr << std::format("   [!] The frame could not be shown: {}\n", e.what());
            }
        });

        // The reader only waits for the end of the stream - the frames themselves
        // reach the callback above.
        std::thread reader([stream, prompt]() {
            while (true) {
                const auto polled = stream->poll(std::chrono::milliseconds(500));
                if (!polled) {
                    std::lock_guard lock(prompt->mutex);
                    prompt->streamFailure = polled.error().message;
                    prompt->streamEnded = true;
                    prompt->stopping = true;
                    break;
                }
                if (stream->finished()) {
                    std::lock_guard lock(prompt->mutex);
                    prompt->streamEnded = true;
                    prompt->stopping = true;
                    break;
                }
            }
            prompt->changed.notify_all();
        });

        // The input thread turns the typed lines into commands.
        std::thread input([prompt]() {
            std::string line;
            while (std::getline(std::cin, line)) {
                {
                    std::lock_guard<std::mutex> lock(prompt->mutex);
                    prompt->commands.push(line);
                }
                prompt->changed.notify_all();
            }
            {
                std::lock_guard<std::mutex> lock(prompt->mutex);
                prompt->stopping = true;
            }
            prompt->changed.notify_all();
        });

        std::cout << std::format("\nPlaying as '{}'. Commands: move | hit_main | hit_off | turn left | turn right | state | events | help | quit\n", name);
        std::cout << "> " << std::flush;

        // The prompt is printed again only when something was written since the
        // last one - a command that succeeds silently does not need a new one.
        bool needPrompt = false;

        bool running = true;
        while (running) {
            std::vector<std::string> commands;

            {
                std::unique_lock<std::mutex> lock(prompt->mutex);

                // The board is redrawn whenever a frame arrives, not only when
                // the player types something.
                prompt->changed.wait_for(lock, std::chrono::milliseconds(200), [&] {
                    return prompt->updated || !prompt->commands.empty() || prompt->stopping;
                });

                if (prompt->updated) {
                    prompt->updated = false;
                    needPrompt = true;
                    std::cout << game::renderBoard(prompt->state);

                    for (std::size_t index = prompt->printedEvents; index < prompt->events.size(); ++index) {
                        const auto& event = prompt->events[index];
                        std::cout << std::format("   turn {} · {}: {}\n",
                            prompt->state.turnNumber, event.eventType, event.description);
                    }
                    prompt->printedEvents = prompt->events.size();
                }

                while (!prompt->commands.empty()) {
                    commands.push_back(prompt->commands.front());
                    prompt->commands.pop();
                }

                if (prompt->stopping && prompt->commands.empty()) {
                    running = false;
                }
            }

            for (const auto& command : commands) {
                if (command == "quit" || command == "exit") {
                    running = false;
                    break;
                }

                if (command == "help") {
                    needPrompt = true;
                    std::cout << "  move | hit_main | hit_off | turn left | turn right | state | events | help | quit\n";
                } else if (command == "events") {
                    needPrompt = true;
                    std::lock_guard<std::mutex> lock(prompt->mutex);
                    for (const auto& event : prompt->events) {
                        std::cout << std::format("   {}: {}\n", event.eventType, event.description);
                    }
                } else if (command == "state") {
                    needPrompt = true;
                    std::lock_guard<std::mutex> lock(prompt->mutex);
                    std::cout << game::renderBoard(prompt->state);
                } else if (command.empty()) {
                    // An empty line only asks for a redraw.
                } else if (const auto parsed = kf::parseCommand(command)) {
                    // The SDK's own grammar decides what a game command is - it is
                    // case-insensitive and tolerant of the spaces, exactly like the
                    // one the server accepts.
                    auto sent = client->sendCommand(*parsed);
                    if (!sent) {
                        needPrompt = true;
                        std::cerr << std::format("   [!] {}\n", sent.error().message);
                    }
                } else {
                    needPrompt = true;
                    std::cerr << "   [!] Unknown command. Type 'help'.\n";
                }
            }

            // The prompt follows every answer, so the player always knows where the
            // next command goes.
            if (needPrompt) {
                needPrompt = false;
                std::cout << "> " << std::flush;
            }
        }

        {
            std::lock_guard<std::mutex> lock(prompt->mutex);
            prompt->stopping = true;
        }
        prompt->changed.notify_all();

        int exitCode = 0;
        std::string failure;
        bool streamEnded = false;
        {
            std::lock_guard<std::mutex> lock(prompt->mutex);
            failure = prompt->streamFailure;
            streamEnded = prompt->streamEnded;
        }

        // A stream that ended badly must not look like a successful session. A
        // session the player ended - with 'quit' or with the end of the input -
        // leaves the stream running, and that is not a failure.
        if (streamEnded && !failure.empty()) {
            std::cerr << std::format("   [!] {}\n", failure);
            exitCode = 1;
        }

        std::cout << "\n" << std::flush;

        // The two threads are still blocked: the input thread inside std::cin and
        // the reader thread inside the stream. Returning from here would let main()
        // return, and std::exit would run the static destructors - the
        // std::ios_base::Init teardown destroys the filebufs of std::cin and
        // std::cout - while those threads are still inside them. That is a data
        // race, and it shows up as an occasional crash or a hang when the player
        // quits. quick_exit ends the process without running the static
        // destructors, so nothing touches the streams under the threads that are
        // still in them.
        //
        // The threads are not joined either: the input thread waits for a line
        // that will never come and the reader thread waits for a stream that
        // stays open, so joining them would hang. quick_exit ends the process
        // before their destructors could run - a std::thread that is still
        // joinable when it is destroyed would call std::terminate.
        std::cout << std::flush;
        std::cerr << std::flush;
        // The two C++ streams are flushed above, and quick_exit does not flush
        // the C-level streams - so std::fflush(nullptr) flushes those.
        std::fflush(nullptr);
        std::quick_exit(exitCode);
    }

    int CliApp::executeSendCmd(const std::vector<std::string>& args) {
        std::string host = cfg_.udpHost;
        int port = cfg_.udpPort;
        uint32_t seq = 1;

        std::vector<std::string> positional;
        for (size_t i = 0; i < args.size(); ++i) {
            if (args[i] == "--host" && i + 1 < args.size()) {
                host = args[++i];
            } else if (args[i] == "--port" && i + 1 < args.size()) {
                port = std::stoi(args[++i]);
            } else if (args[i] == "--seq" && i + 1 < args.size()) {
                seq = static_cast<uint32_t>(std::stoul(args[++i]));
            } else {
                positional.push_back(args[i]);
            }
        }

        if (positional.size() < 3) {
            std::cerr << "Error: send-cmd requires <challenger_name> <secret|otp_seed> <command>\n";
            std::cerr << "Example: kf_client send-cmd Alice s3cret \"hit_main\"\n";
            return 1;
        }

        const std::string name = positional[0];
        const std::string secretOrSeed = positional[1];

        // Combine remaining arguments into commandText
        std::string commandText;
        for (size_t i = 2; i < positional.size(); ++i) {
            if (!commandText.empty()) {
                commandText += " ";
            }
            commandText += positional[i];
        }

        const auto parsed = kf::parseCommand(commandText);
        if (!parsed) {
            std::cerr << std::format("Error: '{}' is not a game command.\n", commandText);
            std::cerr << "The commands are: move, turn left, turn right, hit_main, hit_off\n";
            return 1;
        }

        // The explicit host and port of this one packet travel as a configuration
        // of their own: the facade keeps one for its whole lifetime.
        kf::Config config = sdkConfig();
        config.udpHost = host;
        config.udpPort = port;
        auto client = std::make_shared<kf::Client>(config);

        std::string otpSeedOrCode = secretOrSeed;

        // A six-digit code and a Base32 seed sign the command directly; anything
        // else is tried as a secret first.
        if (!isSixDigits(secretOrSeed) && !secretOrSeed.starts_with("JBSWY3D")) {
            std::cout << std::format("1. Authenticating as '{}' to obtain OTP seed...\n", name);
            const auto login = client->login(name, secretOrSeed);
            if (login) {
                otpSeedOrCode = login->otpSeed;
                std::cout << std::format("   [✓] Authenticated! OTP Seed: {}\n", otpSeedOrCode);
            } else {
                std::cout << std::format("   [i] Login attempt failed ({}), trying as direct OTP seed/code...\n",
                                         login.error().message);
            }
        }

        std::cout << std::format("2. Sending UDP command '{}' to {}:{}...\n", commandText, host, port);
        const auto sent = client->sendCommandAs(name, otpSeedOrCode, *parsed, seq);
        if (!sent) {
            std::cerr << std::format("   [!] Failed to send UDP packet: {}\n", sent.error().message);
            return 1;
        }

        std::cout << "   [✓] UDP packet sent successfully!\n";
        std::cout << std::format("   [✓] {} bytes, sequence {}\n", *sent, seq);

        return 0;
    }

} // namespace cli
