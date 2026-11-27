#include "cli/CliApp.h"

#include "kf/sdk/crypto/ClientKeyManager.h"
#include "kf/sdk/crypto/JwtPayload.h"
#include "kf/sdk/crypto/OpensslRsaEncryptor.h"
#include "kf/sdk/crypto/OtpService.h"
#include "game/BoardRenderer.h"
#include "http/SseClient.h"
#include "kf/sdk/http/CprHttpClient.hpp"
#include "services/AuthService.h"
#include "services/AvatarService.h"
#include "services/ChallengerService.h"
#include "services/KeyService.h"
#include "services/MatchService.h"
#include "services/UdpCommandService.h"
#include "udp/UdpClient.h"

#include <algorithm>
#include <condition_variable>
#include <cpr/cpr.h>
#include <cstdio>
#include <cstdlib>
#include <format>
#include <iostream>
#include <memory>
#include <mutex>
#include <nlohmann/json.hpp>
#include <queue>
#include <thread>

namespace cli {

    namespace {
        // How many events the interactive prompt keeps in memory. The oldest ones
        // are dropped when the list grows over it.
        constexpr std::size_t MAX_PROMPT_EVENTS = 50;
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

    std::expected<AuthenticatedChallenger, std::string>
    CliApp::authenticate(const std::string& name, const std::string& secret) {
        auto http = std::make_shared<kf::http::CprHttpClient>();
        auto serverEncryptor = std::make_shared<kf::crypto::OpensslRsaEncryptor>();
        auto clientKeyManager = std::make_shared<kf::crypto::ClientKeyManager>();
        auto keyService = std::make_shared<services::KeyService>(http, serverEncryptor, cfg_);
        services::AuthService auth(http, serverEncryptor, clientKeyManager, keyService, cfg_);

        if (auto r = clientKeyManager->generate(); !r) {
            return std::unexpected(std::format("Failed to generate client keys: {}", r.error()));
        }

        auto loginResult = auth.login(name, secret);
        if (!loginResult) {
            return std::unexpected(std::format("Login failed: {}", loginResult.error()));
        }

        const auto& login = loginResult.value();

        auto id = kf::crypto::extractSubject(login.jwt);
        if (!id) {
            return std::unexpected(std::format("Cannot read the challenger id: {}", id.error()));
        }

        return AuthenticatedChallenger{*id, login.jwt, login.otp};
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

        auto http = std::make_shared<kf::http::CprHttpClient>();
        auto serverEncryptor = std::make_shared<kf::crypto::OpensslRsaEncryptor>();
        auto keyService = std::make_shared<services::KeyService>(http, serverEncryptor, cfg_);
        services::ChallengerService challengers(http, serverEncryptor, cfg_);

        std::cout << "1. Fetching server public key...\n";
        if (auto r = keyService->ensureLoaded(); !r) {
            std::cerr << std::format("   [!] Failed to load key: {}\n", r.error());
            return 1;
        }
        std::cout << "   [✓] Server key loaded.\n";

        models::ChallengerRequest req{.name = name, .secret = secret};

        std::cout << std::format("2. Creating challenger '{}'...\n", req.name);
        auto result = challengers.createChallenger(req);
        if (!result) {
            std::cerr << std::format("   [!] createChallenger failed: {}\n", result.error());
            return 1;
        }

        std::cout << "   [✓] Success!\n";
        std::cout << "Server response:\n" << result.value() << '\n';

        if (avatarPath.empty()) return 0;

        auto id = services::ChallengerService::parseChallengerId(result.value());
        if (!id) {
            std::cerr << std::format("   [!] Cannot read the new challenger's id: {}\n", id.error());
            return 1;
        }

        std::cout << "3. Authenticating to upload the avatar...\n";
        auto auth = authenticate(name, secret);
        if (!auth) {
            std::cerr << std::format("   [!] {}\n", auth.error());
            return 1;
        }

        services::AvatarService avatars(http, cfg_);

        std::cout << std::format("4. Uploading avatar '{}'...\n", avatarPath);
        auto uploaded = avatars.uploadAvatar(*id, avatarPath, auth->jwt);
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

        auto http = std::make_shared<kf::http::CprHttpClient>();
        auto serverEncryptor = std::make_shared<kf::crypto::OpensslRsaEncryptor>();
        auto clientKeyManager = std::make_shared<kf::crypto::ClientKeyManager>();
        auto keyService = std::make_shared<services::KeyService>(http, serverEncryptor, cfg_);
        services::AuthService auth(http, serverEncryptor, clientKeyManager, keyService, cfg_);

        std::cout << "1. Generating client RSA key pair...\n";
        if (auto r = clientKeyManager->generate(); !r) {
            std::cerr << std::format("   [!] Failed to generate client keys: {}\n", r.error());
            return 1;
        }
        std::cout << "   [✓] Client key pair generated.\n";

        std::cout << std::format("2. Authenticating as '{}'...\n", name);
        auto loginResult = auth.login(name, secret);
        if (!loginResult) {
            std::cerr << std::format("   [!] Login failed: {}\n", loginResult.error());
            return 1;
        }
        std::cout << "   [✓] Successfully obtained and decrypted JWT token!\n";

        // 3. Test the token
        const auto authResult = loginResult.value();
        std::cout << std::format("   [✓] OTP Seed: {}\n", authResult.otp);
        std::cout << "3. Testing token against "<< cfg_.testUrl <<" endpoint...\n";

        auto r = cpr::Get(
            cpr::Url{cfg_.testUrl},
            cpr::Header{{"Authorization", "Bearer " + authResult.jwt}}
        );

        if (r.error.code == cpr::ErrorCode::OK) {
            std::cout << std::format("   [✓] GET {} response ({}): {}\n", cfg_.testUrl, r.status_code, r.text);
        } else {
            std::cerr << std::format("   [!] GET {} failed: {}\n", cfg_.testUrl, r.error.message);
            return 1;
        }

        // 4. Test OTP
        std::cout << "4. Testing OTP against "<<cfg_.testOtpUrl<<" endpoint...\n";
        auto otpCodeResult = kf::crypto::OtpService::generateTotp(authResult.otp);
        if (!otpCodeResult) {
            std::cerr << std::format("   [!] Failed to generate OTP code: {}\n", otpCodeResult.error());
            return 1;
        }
        std::cout << std::format("   [✓] Generated OTP code: {}\n", *otpCodeResult);

        auto rOtp = cpr::Get(
            cpr::Url{cfg_.testOtpUrl},
            cpr::Parameters{{"ChallengerName", name}, {"OtpCode", *otpCodeResult}}
        );

        if (rOtp.error.code == cpr::ErrorCode::OK) {
            std::cout << std::format("   [✓] GET {} response ({}): {}\n", cfg_.testOtpUrl, rOtp.status_code, rOtp.text);
            if (rOtp.status_code < 200 || rOtp.status_code >= 300) {
                std::cerr << std::format("   [!] GET {} returned error status: {}\n", cfg_.testOtpUrl, rOtp.status_code);
                return 1;
            }
        } else {
            std::cerr << std::format("   [!] GET {} failed: {}\n", cfg_.testOtpUrl, rOtp.error.message);
            return 1;
        }

        // 5. Lobby info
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

        std::string jwtToken = secretOrToken;
        if (!secretOrToken.starts_with("eyJ")) {
            // Treat as secret, perform login to obtain JWT
            auto http = std::make_shared<kf::http::CprHttpClient>();
            auto serverEncryptor = std::make_shared<kf::crypto::OpensslRsaEncryptor>();
            auto clientKeyManager = std::make_shared<kf::crypto::ClientKeyManager>();
            auto keyService = std::make_shared<services::KeyService>(http, serverEncryptor, cfg_);
            services::AuthService auth(http, serverEncryptor, clientKeyManager, keyService, cfg_);

            if (auto r = clientKeyManager->generate(); !r) {
                std::cerr << "   [!] Failed to generate client key pair for authentication.\n";
                return 1;
            }

            std::cout << std::format("1. Authenticating as '{}' to obtain JWT token...\n", name);
            auto loginResult = auth.login(name, secretOrToken);
            if (!loginResult) {
                std::cerr << std::format("   [!] Authentication failed: {}\n", loginResult.error());
                return 1;
            }
            jwtToken = loginResult->jwt;
            std::cout << "   [✓] Authentication successful.\n";
        }

        std::cout << std::format("2. Setting challenger '{}' ready status to {} (JWT protected)...\n", name, isReady ? "ready" : "unready");

        nlohmann::json payload = {
            {"challengerName", name},
            {"isReady", isReady}
        };

        if (isReady) {
            // The server holds the request until an opponent shows up or its wait window
            // runs out, so the client has to wait longer than the default one.
            std::cout << "   [⏳] Waiting up to 60 seconds for an opponent...\n";
        }

        auto r = cpr::Post(
            cpr::Url{cfg_.lobbyUrl},
            cpr::Header{
                {"Content-Type", "application/json"},
                {"Authorization", "Bearer " + jwtToken}
            },
            cpr::Body{payload.dump()},
            cpr::Timeout{std::chrono::seconds{90}}
        );

        if (r.error.code == cpr::ErrorCode::OK) {
            if (r.status_code == 408) {
                // The wait window ran out without an opponent - the challenger stays ready.
                std::cout << "   [⏳] Ready - no opponent yet. Still in the queue, run 'lobby' to check.\n";
                return 0;
            }
            if (r.status_code >= 200 && r.status_code < 300) {
                std::cout << std::format("   [✓] Success (HTTP {}): {}\n", r.status_code, r.text);

                // A match may have started - the server answers with its id and the opponent.
                try {
                    auto body = nlohmann::json::parse(r.text);
                    if (body.contains("matchId") && !body["matchId"].is_null()) {
                        std::cout << std::format("   [⚔] Match started! id={} opponent={}\n",
                            body["matchId"].get<std::string>(),
                            body.value("opponent", std::string("unknown")));
                    } else if (isReady) {
                        // Ready, but no opponent yet - the match starts with the next challenger.
                        std::cout << "   [⏳] Ready - waiting for an opponent. Run 'lobby' to check for a match.\n";
                    }
                } catch (const nlohmann::json::exception&) {
                    // The response was not JSON - the raw text above already told the story.
                }

                return 0;
            } else {
                std::cerr << std::format("   [!] Request failed with HTTP {}: {}\n", r.status_code, r.text);
                return 1;
            }
        } else {
            std::cerr << std::format("   [!] Failed to connect to lobby endpoint: {}\n", r.error.message);
            return 1;
        }
    }

    int CliApp::executeLobby(const std::vector<std::string>& /*args*/) {
        std::cout << "Fetching lobby status...\n";

        auto r = cpr::Get(
            cpr::Url{cfg_.lobbyUrl}
        );

        if (r.error.code == cpr::ErrorCode::OK) {
            if (r.status_code >= 200 && r.status_code < 300) {
                std::cout << std::format("   [✓] HTTP {}:\n", r.status_code);
                try {
                    auto j = nlohmann::json::parse(r.text);
                    int waitingCount = j.value("waitingCount", 0);
                    std::cout << std::format("   Waiting fighters: {}\n", waitingCount);
                    if (j.contains("players") && j["players"].is_array()) {
                        for (const auto& p : j["players"]) {
                            std::string pname = p.value("name", "unknown");
                            bool ready = p.value("isReady", false);
                            std::string status = p.value("status", ready ? "ready" : "unready");
                            std::cout << std::format("   - {} [{}]", pname, status);

                            // A challenger in a live match - the id and the opponent are
                            // reported for both players of the match.
                            std::string matchId;
                            std::string opponent;
                            if (p.contains("matchId") && p["matchId"].is_string()) {
                                matchId = p["matchId"].get<std::string>();
                            }
                            if (p.contains("opponent") && p["opponent"].is_string()) {
                                opponent = p["opponent"].get<std::string>();
                            }
                            if (!matchId.empty() && !opponent.empty()) {
                                std::cout << std::format(" ⚔ vs {} (match {})", opponent, matchId);
                            }
                            std::cout << "\n";
                        }
                    } else if (j.contains("queue") && j["queue"].is_array()) {
                        for (const auto& q : j["queue"]) {
                            std::cout << std::format("   - {}\n", q.get<std::string>());
                        }
                    }
                } catch (const std::exception& e) {
                    std::cout << r.text << '\n';
                }
                return 0;
            } else {
                std::cerr << std::format("   [!] Request failed with HTTP {}: {}\n", r.status_code, r.text);
                return 1;
            }
        } else {
            std::cerr << std::format("   [!] Failed to connect to lobby endpoint: {}\n", r.error.message);
            return 1;
        }
    }

    int CliApp::executeMatch(const std::vector<std::string>& args) {
        if (args.empty()) {
            std::cerr << "Error: match requires <match_id>\n";
            std::cerr << "Example: kf_client match 6f1c2f0e-1a2b-4c3d-8e9f-0a1b2c3d4e5f\n";
            return 1;
        }

        auto http = std::make_shared<kf::http::CprHttpClient>();
        services::MatchService matches(http, cfg_);

        auto state = matches.getState(args[0]);
        if (!state) {
            std::cerr << std::format("   [!] {}\n", state.error());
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

        auto http = std::make_shared<kf::http::CprHttpClient>();
        services::MatchService matches(http, cfg_);

        http::SseClient stream(matches.streamUrl(args[0]), [&](std::string_view frame) {
            // The handler runs inside a libcurl write callback. An exception
            // unwinding through the C frames is undefined behaviour, so nothing
            // in here is allowed to escape.
            try {
                auto parsed = services::MatchService::parseFrame(std::string(frame));
                if (!parsed) {
                    std::cerr << std::format("   [!] {}\n", parsed.error());
                    return;
                }

                for (const auto& event : parsed->events) {
                    std::cout << std::format("   turn {} · {}: {}\n",
                        parsed->turnNumber, event.eventType, event.description);
                }

                std::cout << game::renderBoard(parsed->state);
                std::cout << std::flush;
            } catch (const std::exception& e) {
                std::cerr << std::format("   [!] The frame could not be shown: {}\n", e.what());
            }
        });

        std::cout << std::format("Watching match {} - press Ctrl-C to stop.\n", args[0]);
        std::cout << std::flush;

        const auto failure = kf::http::describeStreamOutcome(stream.run());
        if (!failure.empty()) {
            std::cerr << std::format("   [!] {}\n", failure);
            return 1;
        }

        return 0;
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

        std::cout << std::format("1. Authenticating as '{}'...\n", name);
        auto auth = authenticate(name, secret);
        if (!auth) {
            std::cerr << std::format("   [!] {}\n", auth.error());
            return 1;
        }
        std::cout << "   [✓] Authenticated.\n";

        // The ready request waits for an opponent and answers with the match id.
        std::cout << "2. Joining the lobby...\n";
        std::cout << "   [⏳] Waiting up to 60 seconds for an opponent...\n";
        nlohmann::json payload = {
            {"challengerName", name},
            {"isReady", true}
        };

        auto ready = cpr::Post(
            cpr::Url{cfg_.lobbyUrl},
            cpr::Header{
                {"Content-Type", "application/json"},
                {"Authorization", "Bearer " + auth->jwt}
            },
            cpr::Body{payload.dump()},
            cpr::Timeout{std::chrono::seconds{90}}
        );

        if (ready.error.code != cpr::ErrorCode::OK) {
            std::cerr << std::format("   [!] Failed to connect to the lobby endpoint: {}\n",
                ready.error.message);
            return 1;
        }

        std::string matchId;
        std::string lobbyMessage;
        try {
            auto body = nlohmann::json::parse(ready.text);
            if (body.contains("message") && body["message"].is_string()) {
                lobbyMessage = body["message"].get<std::string>();
            }
            if (body.contains("matchId") && body["matchId"].is_string()) {
                matchId = body["matchId"].get<std::string>();
            }
        } catch (const nlohmann::json::exception&) {
            // The message below says what is missing.
        }

        if (ready.status_code != 200) {
            // The lobby explains itself in the message field - the raw body is the
            // fallback for a response that is not JSON at all.
            const auto detail = lobbyMessage.empty() ? ready.text : lobbyMessage;
            std::cerr << std::format("   [!] The lobby refused the ready request (HTTP {}): {}\n",
                ready.status_code, detail);
            return 1;
        }

        if (matchId.empty()) {
            if (!lobbyMessage.empty()) {
                std::cerr << std::format("   [!] {}\n", lobbyMessage);
            }
            std::cerr << "   [!] No opponent showed up - there is no match to play.\n";
            return 1;
        }
        std::cout << std::format("   [✓] Match {}\n", matchId);

        return runMatchPrompt(name, auth->otpSeed, matchId);
    }

    int CliApp::runMatchPrompt(
        const std::string& name,
        const std::string& otpSeed,
        const std::string& matchId) {
        auto http = std::make_shared<kf::http::CprHttpClient>();
        services::MatchService matches(http, cfg_);

        // The UDP client is built the way executeSendCmd builds it, so the prompt
        // sends over the same socket as the send-cmd command.
        auto udpClient = std::make_shared<udp::UdpClient>();
        services::UdpCommandService udpService(udpClient, cfg_);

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

        // The stream is held by a shared pointer: the reader thread outlives this
        // function, and a reference to a local would dangle the moment the prompt
        // returns.
        auto stream = std::make_shared<http::SseClient>(
            matches.streamUrl(matchId), [prompt](std::string_view frame) {
            // The handler runs inside a libcurl write callback. An exception
            // unwinding through the C frames is undefined behaviour, so nothing
            // in here is allowed to escape.
            try {
                auto parsed = services::MatchService::parseFrame(std::string(frame));
                if (!parsed) {
                    // A frame the client cannot read must not freeze the board in
                    // silence - the watch command says so too.
                    std::cerr << std::format("   [!] {}\n", parsed.error());
                    return;
                }

                {
                    std::lock_guard<std::mutex> lock(prompt->mutex);
                    if (prompt->stopping) return;

                    prompt->state = parsed->state;
                    for (const auto& event : parsed->events) {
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

        // The stream thread owns the connection - cpr::Get blocks for as long as the
        // server keeps it open.
        std::thread reader([stream, prompt]() {
            // The same rules the watch command uses: a 404, a status that is not
            // 200 and a transport error are all reported, and they end the session
            // with a non-zero code. A transport error is the case of a stream that
            // was reset in the middle - the status is still 200, and only the
            // error tells that the stream never finished.
            const auto failure = kf::http::describeStreamOutcome(stream->run());
            {
                std::lock_guard<std::mutex> lock(prompt->mutex);
                prompt->streamFailure = failure;
                prompt->streamEnded = true;
                prompt->stopping = true;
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

        std::cout << "\nCommands: move | hit_main | hit_off | turn left | turn right | state | events | help | quit\n";
        std::cout << "> " << std::flush;

        // The prompt is printed again only when something was written since the
        // last one - a command that succeeds silently does not need a new one.
        bool needPrompt = false;

        bool running = true;
        while (running) {
            std::vector<std::string> commands;

            {
                std::unique_lock<std::mutex> lock(prompt->mutex);

                // The board is redrawn whenever a frame arrives, not only when the
                // player types something.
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
                } else if (services::UdpCommandService::isStandardGameCommand(command)) {
                    // The client's own grammar decides what a game command is - it is
                    // case-insensitive and tolerant of the spaces, exactly like the
                    // one the server accepts.
                    auto sent = udpService.sendCommand(name, otpSeed, command);
                    if (!sent) {
                        needPrompt = true;
                        std::cerr << std::format("   [!] {}\n", sent.error());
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
        // the reader thread inside libcurl. Returning from here would let main()
        // return, and std::exit would run the static destructors - the
        // std::ios_base::Init teardown destroys the filebufs of std::cin and
        // std::cout - while those threads are still inside them. That is a data
        // race, and it shows up as an occasional crash or a hang when the player
        // quits. quick_exit ends the process without running the static
        // destructors, so nothing touches the streams or the curl handle under the
        // threads that are still in them.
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

        std::string name = positional[0];
        std::string secretOrSeed = positional[1];

        // Combine remaining arguments into commandText
        std::string commandText;
        for (size_t i = 2; i < positional.size(); ++i) {
            if (!commandText.empty()) {
                commandText += " ";
            }
            commandText += positional[i];
        }

        if (!services::UdpCommandService::isStandardGameCommand(commandText)) {
            std::cout << std::format("   [!] Notice: '{}' is not a recognized standard game command pattern.\n", commandText);
        }

        std::string otpSeedOrCode = secretOrSeed;

        // If secretOrSeed is not directly a 6-digit code or likely Base32 seed, attempt HTTP login first
        bool isSixDigits = secretOrSeed.size() == 6 &&
                           std::all_of(secretOrSeed.begin(), secretOrSeed.end(), ::isdigit);

        if (!isSixDigits) {
            // Check if login is possible with this as secret
            auto http = std::make_shared<kf::http::CprHttpClient>();
            auto serverEncryptor = std::make_shared<kf::crypto::OpensslRsaEncryptor>();
            auto clientKeyManager = std::make_shared<kf::crypto::ClientKeyManager>();
            auto keyService = std::make_shared<services::KeyService>(http, serverEncryptor, cfg_);
            services::AuthService auth(http, serverEncryptor, clientKeyManager, keyService, cfg_);

            if (clientKeyManager->generate()) {
                std::cout << std::format("1. Authenticating as '{}' to obtain OTP seed...\n", name);
                auto loginResult = auth.login(name, secretOrSeed);
                if (loginResult) {
                    otpSeedOrCode = loginResult->otp;
                    std::cout << std::format("   [✓] Authenticated! OTP Seed: {}\n", otpSeedOrCode);
                } else {
                    std::cout << std::format("   [i] Login attempt failed ({}), trying as direct OTP seed/code...\n", loginResult.error());
                }
            }
        }

        auto udpClient = std::make_shared<udp::UdpClient>();
        services::UdpCommandService udpService(udpClient, cfg_);

        std::cout << std::format("2. Sending UDP command '{}' to {}:{}...\n", commandText, host, port);
        auto result = udpService.sendCommand(name, otpSeedOrCode, commandText, seq, host, port);
        if (!result) {
            std::cerr << std::format("   [!] Failed to send UDP packet: {}\n", result.error());
            return 1;
        }

        const auto& packet = *result;
        std::cout << "   [✓] UDP packet sent successfully!\n";
        std::cout << std::format("   [✓] Payload: {}\n", packet.toJson());
        std::cout << std::format("   [✓] Sequence: {}, Timestamp: {}, OTP Code: {}\n",
            packet.sequenceNumber, packet.timestamp, packet.otpCode);

        return 0;
    }

} // namespace cli
