// The C ABI: the wrapper that turns the C++ objects into the plain structs
// and the status codes of the header.
//
// Nothing throws across the boundary: every call catches and reports.
//
// The client behind the ABI owns the session - the name, the bearer token and
// the OTP seed - so a caller that logged in can send a command without
// repeating its credentials.

#include "kf/sdk/c/kf_sdk.h"

#include "kf/sdk/Config.hpp"
#include "kf/sdk/Enums.hpp"
#include "kf/sdk/Error.hpp"
#include "kf/sdk/Models.hpp"
#include "kf/sdk/UdpPacket.hpp"
#include "kf/sdk/crypto/AesGcmDecryptor.h"
#include "kf/sdk/crypto/Base64.h"
#include "kf/sdk/crypto/ClientKeyManager.h"
#include "kf/sdk/crypto/OtpService.h"
#include "kf/sdk/crypto/OpensslRsaEncryptor.h"
#include "kf/sdk/http/CprEventStream.hpp"
#include "kf/sdk/http/CprHttpClient.hpp"
#include "kf/sdk/http/IHttpClient.hpp"

#include <algorithm>
#include <atomic>
#include <chrono>
#include <condition_variable>
#include <cstring>
#include <deque>
#include <exception>
#include <memory>
#include <mutex>
#include <optional>
#include <span>
#include <string>
#include <thread>
#include <vector>

#include <nlohmann/json.hpp>

#ifdef _WIN32
#include <winsock2.h>
#include <ws2tcpip.h>
#pragma comment(lib, "ws2_32.lib")
#else
#include <arpa/inet.h>
#include <netdb.h>
#include <netinet/in.h>
#include <sys/socket.h>
#include <sys/types.h>
#include <unistd.h>
#endif

namespace {

    constexpr std::string_view jwtPrefix = "JWT:";
    constexpr std::string_view otpSeparator = "__OTP:";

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

    auto nullArgument() -> kf::Error {
        return kf::makeError(kf::ErrorCode::Protocol, "A null argument was passed.");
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

    /// The error of an HTTP status the caller did not expect.
    auto httpError(int status, std::string_view what) -> kf::Error {
        return kf::makeError(kf::errorCodeForStatus(status),
                              std::string{what} + " (HTTP " + std::to_string(status) + ").",
                              status);
    }

    auto isSixDigits(std::string_view text) -> bool {
        return text.size() == 6 && std::all_of(text.begin(), text.end(), [](char c) {
            return c >= '0' && c <= '9';
        });
    }

    /// Sends one datagram. The SDK has no UDP transport of its own yet, so the
    /// socket lives here until the transport arrives.
    auto sendDatagram(const std::string& host, int port, std::string_view payload)
        -> kf::Result<std::size_t>
    {
        if (payload.empty()) {
            return std::unexpected(kf::makeError(kf::ErrorCode::Protocol,
                                                 "Cannot send an empty UDP packet."));
        }

        struct addrinfo hints{};
        hints.ai_family = AF_UNSPEC;
        hints.ai_socktype = SOCK_DGRAM;
        hints.ai_protocol = IPPROTO_UDP;

        struct addrinfo* res = nullptr;
        const std::string portText = std::to_string(port);
        if (getaddrinfo(host.c_str(), portText.c_str(), &hints, &res) != 0) {
            return std::unexpected(kf::makeError(kf::ErrorCode::Transport,
                                                 "The UDP host could not be resolved."));
        }

#ifdef _WIN32
        SOCKET sockfd = socket(res->ai_family, res->ai_socktype, res->ai_protocol);
        if (sockfd == INVALID_SOCKET) {
            freeaddrinfo(res);
            return std::unexpected(kf::makeError(kf::ErrorCode::Transport,
                                                 "The UDP socket could not be created."));
        }
#else
        const int sockfd = socket(res->ai_family, res->ai_socktype, res->ai_protocol);
        if (sockfd < 0) {
            freeaddrinfo(res);
            return std::unexpected(kf::makeError(kf::ErrorCode::Transport,
                                                 "The UDP socket could not be created."));
        }
#endif

        const auto sent = sendto(sockfd,
                                 payload.data(),
                                 static_cast<int>(payload.size()),
                                 0,
                                 res->ai_addr,
                                 static_cast<socklen_t>(res->ai_addrlen));

        freeaddrinfo(res);
#ifdef _WIN32
        closesocket(sockfd);
#else
        close(sockfd);
#endif

        if (sent < 0) {
            return std::unexpected(kf::makeError(kf::ErrorCode::Transport,
                                                 "The UDP packet could not be sent."));
        }
        return static_cast<std::size_t>(sent);
    }

} // namespace

/// The state behind a stream. The worker thread owns a copy of the shared
/// pointer, so a caller that destroys the handle while the stream is still
/// open leaves the thread alone.
struct StreamState {
    std::mutex mutex;
    std::condition_variable ready;
    std::deque<kf::MatchEventFrame> frames;
    bool closed{false};
    bool finished{false};
    std::string failure;
    int failureStatus{0};
    kf_sdk_frame_callback onFrame{nullptr};
    kf_sdk_error_callback onError{nullptr};
    void* userData{nullptr};
};

struct kf_sdk_client {
    kf::Config config;
    std::unique_ptr<kf::http::IHttpClient> http;
    std::unique_ptr<kf::crypto::OpensslRsaEncryptor> encryptor;
    std::unique_ptr<kf::crypto::ClientKeyManager> keyManager;

    std::string name;
    std::string jwt;
    std::string otpSeed;

    /// Fetches the server's public key once and loads it into the encryptor.
    auto ensurePublicKey() -> kf::Result<void> {
        const auto response = http->get(config.publicKeyUrl);
        if (!response) {
            return std::unexpected(response.error());
        }
        if (response->status < 200 || response->status >= 300) {
            return std::unexpected(httpError(response->status, "The public key could not be read."));
        }

        const auto json = nlohmann::json::parse(response->body, nullptr, false);
        if (json.is_discarded() || !json.contains("result") || !json["result"].is_string()) {
            return std::unexpected(kf::makeError(kf::ErrorCode::Protocol,
                                                 "The public key response has no 'result' string."));
        }

        const auto loaded = encryptor->loadPublicKeyPem(json["result"].get<std::string>());
        if (!loaded) {
            return std::unexpected(kf::makeError(kf::ErrorCode::Crypto, loaded.error()));
        }
        return {};
    }

    /// Encrypts an inner payload and wraps it into the envelope the API takes.
    auto envelope(const std::string& innerJson, std::string_view openPayload)
        -> kf::Result<std::string>
    {
        const auto bytes = std::as_bytes(std::span{innerJson.data(), innerJson.size()});
        const auto encrypted = encryptor->encrypt(bytes);
        if (!encrypted) {
            return std::unexpected(kf::makeError(kf::ErrorCode::Crypto, encrypted.error()));
        }

        const nlohmann::json wrapped{
            {"Algorithm", "RSA-OAEP-SHA256"},
            {"Version", "1.0"},
            {"Payload", kf::crypto::base64Encode(
                            std::as_bytes(std::span{encrypted->data(), encrypted->size()}))},
            {"OpenPayload", std::string{openPayload}}
        };
        return wrapped.dump();
    }

    [[nodiscard]] auto hasSession() const -> bool { return !jwt.empty(); }
};

struct kf_sdk_stream {
    std::shared_ptr<StreamState> state;
    std::thread worker;
};

namespace {

    /// Runs the event stream of a match and hands the frames to the state.
    auto runStream(std::shared_ptr<StreamState> state, std::string url) -> void {
        kf::http::CprEventStream stream{std::move(url)};

        const auto outcome = stream.run([state](std::string_view payload) {
            const auto frame = kf::parseMatchEventFrameText(payload);
            if (!frame) {
                return;
            }

            kf_sdk_frame copy{};
            copyFrame(copy, *frame);

            kf_sdk_frame_callback callback = nullptr;
            void* userData = nullptr;
            {
                std::lock_guard lock{state->mutex};
                if (state->closed) {
                    return;
                }
                state->frames.push_back(*frame);
                callback = state->onFrame;
                userData = state->userData;
            }
            state->ready.notify_all();

            if (callback != nullptr) {
                callback(&copy, userData);
            }
        });

        kf_sdk_error_callback errorCallback = nullptr;
        void* userData = nullptr;
        {
            std::lock_guard lock{state->mutex};
            state->finished = true;
            if (!outcome) {
                state->failure = outcome.error();
            } else if (*outcome != 200) {
                state->failure = "The match stream ended with HTTP " + std::to_string(*outcome) + ".";
                state->failureStatus = *outcome;
            }
            errorCallback = state->onError;
            userData = state->userData;
        }
        state->ready.notify_all();

        if (errorCallback != nullptr && !state->failure.empty()) {
            kf_sdk_error error{};
            error.code = KF_SDK_ERR_TRANSPORT;
            error.http_status = state->failureStatus;
            copyString(error.message, sizeof(error.message), state->failure);
            errorCallback(&error, userData);
        }
    }

    /// The session the client holds, or the reason it has none.
    auto sessionOf(const kf_sdk_client& client) -> kf::Result<std::pair<std::string, std::string>> {
        if (!client.hasSession()) {
            return std::unexpected(kf::makeError(
                kf::ErrorCode::Unauthorised,
                "The client has no session - log in before calling this."));
        }
        return std::pair{client.name, client.otpSeed};
    }

    /// Builds the packet of one command and sends it.
    auto sendCommand(kf_sdk_client& client, const std::string& name,
                     const std::string& otpSeedOrCode, kf::Command command, std::uint32_t seq)
        -> kf::Result<kf::UdpPacket>
    {
        if (name.empty()) {
            return std::unexpected(kf::makeError(kf::ErrorCode::Protocol,
                                                 "The challenger name cannot be empty."));
        }
        if (otpSeedOrCode.empty()) {
            return std::unexpected(kf::makeError(kf::ErrorCode::Protocol,
                                                 "The OTP seed or code cannot be empty."));
        }

        std::string otpCode;
        if (isSixDigits(otpSeedOrCode)) {
            otpCode = otpSeedOrCode;
        } else {
            const auto generated = kf::crypto::OtpService::generateTotp(otpSeedOrCode);
            if (!generated) {
                return std::unexpected(kf::makeError(kf::ErrorCode::Crypto, generated.error()));
            }
            otpCode = *generated;
        }

        const auto timestamp = std::chrono::duration_cast<std::chrono::milliseconds>(
                                   std::chrono::system_clock::now().time_since_epoch())
                                   .count();

        const kf::UdpPacket packet{
            .protocolVersion = 1,
            .sequenceNumber = seq,
            .timestamp = timestamp,
            .challengerName = name,
            .otpCode = std::move(otpCode),
            .commandText = std::string{kf::toString(command)}
        };

        const auto sent = sendDatagram(client.config.udpHost, client.config.udpPort, packet.toJson());
        if (!sent) {
            return std::unexpected(sent.error());
        }
        return packet;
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
            const std::string base{config->base_url};
            client->config = base.empty() ? kf::Config{} : kf::Config{base};
            const std::string host{config->udp_host};
            if (!host.empty()) {
                client->config.udpHost = host;
            }
            if (config->udp_port > 0) {
                client->config.udpPort = config->udp_port;
            }
        }
        client->http = std::make_unique<kf::http::CprHttpClient>();
        client->encryptor = std::make_unique<kf::crypto::OpensslRsaEncryptor>();
        client->keyManager = std::make_unique<kf::crypto::ClientKeyManager>();

        const auto generated = client->keyManager->generate();
        if (!generated) {
            reportError(error, kf::makeError(kf::ErrorCode::Crypto, generated.error()));
            return nullptr;
        }
        return client.release();
    } catch (const std::bad_alloc&) {
        reportError(error, kf::makeError(kf::ErrorCode::OutOfMemory, "The SDK ran out of memory."));
        return nullptr;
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
        reportError(error, nullArgument());
        return KF_SDK_ERR_PROTOCOL;
    }

    try {
        const auto key = client->ensurePublicKey();
        if (!key) {
            reportError(error, key.error());
            return statusOf(key.error().code);
        }

        const nlohmann::json inner{
            {"ChallengerName", std::string{name}},
            {"Secret", std::string{secret}}
        };

        // The create endpoint ignores the open payload - the server encrypts
        // its answer to the client only when it hands out a token.
        const auto wrapped = client->envelope(inner.dump(), "");
        if (!wrapped) {
            reportError(error, wrapped.error());
            return statusOf(wrapped.error().code);
        }

        const auto response = client->http->post(client->config.challengerUrl, *wrapped,
                                                 "application/json");
        if (!response) {
            reportError(error, response.error());
            return statusOf(response.error().code);
        }
        if (response->status < 200 || response->status >= 300) {
            reportError(error, httpError(response->status, "The challenger was not created."));
            return statusOf(kf::errorCodeForStatus(response->status));
        }
        return KF_SDK_OK;
    } catch (const std::bad_alloc&) {
        reportError(error, kf::makeError(kf::ErrorCode::OutOfMemory, "The SDK ran out of memory."));
        return KF_SDK_ERR_OUT_OF_MEMORY;
    } catch (const std::exception& e) {
        reportError(error, kf::makeError(kf::ErrorCode::Transport, e.what()));
        return KF_SDK_ERR_TRANSPORT;
    }
}

int kf_sdk_client_login(kf_sdk_client* client, const char* name, const char* secret,
                        kf_sdk_session* out, kf_sdk_error* error) {
    clearError(error);
    if (client == nullptr || name == nullptr || secret == nullptr) {
        reportError(error, nullArgument());
        return KF_SDK_ERR_PROTOCOL;
    }

    try {
        const auto key = client->ensurePublicKey();
        if (!key) {
            reportError(error, key.error());
            return statusOf(key.error().code);
        }

        const nlohmann::json inner{
            {"ChallengerName", std::string{name}},
            {"Secret", std::string{secret}}
        };

        // The server encrypts its answer with the public key of the client, so
        // it travels in the open part of the envelope.
        const auto wrapped = client->envelope(inner.dump(), client->keyManager->getPublicKeyPem());
        if (!wrapped) {
            reportError(error, wrapped.error());
            return statusOf(wrapped.error().code);
        }

        const auto response = client->http->post(client->config.loginUrl, *wrapped,
                                                 "application/json");
        if (!response) {
            reportError(error, response.error());
            return statusOf(response.error().code);
        }
        if (response->status < 200 || response->status >= 300) {
            reportError(error, httpError(response->status, "The login was refused."));
            return statusOf(kf::errorCodeForStatus(response->status));
        }

        const auto json = nlohmann::json::parse(response->body, nullptr, false);
        if (json.is_discarded() || !json.contains("resultValue")) {
            reportError(error, kf::makeError(kf::ErrorCode::Protocol,
                                             "The login response has no resultValue."));
            return KF_SDK_ERR_PROTOCOL;
        }

        const auto& result = json["resultValue"];
        const auto encryptedKey = kf::crypto::base64Decode(result.value("encryptedKey", ""));
        const auto nonce = kf::crypto::base64Decode(result.value("nonce", ""));
        const auto ciphertext = kf::crypto::base64Decode(result.value("ciphertext", ""));
        const auto tag = kf::crypto::base64Decode(result.value("tag", ""));
        if (!encryptedKey || !nonce || !ciphertext || !tag) {
            reportError(error, kf::makeError(kf::ErrorCode::Protocol,
                                             "The login response carries no encrypted key."));
            return KF_SDK_ERR_PROTOCOL;
        }

        const auto aesKey = client->keyManager->decrypt(*encryptedKey);
        if (!aesKey) {
            reportError(error, kf::makeError(kf::ErrorCode::Crypto, aesKey.error()));
            return KF_SDK_ERR_CRYPTO;
        }

        const auto plaintext = kf::crypto::AesGcmDecryptor::decrypt(
            std::as_bytes(std::span{aesKey->data(), aesKey->size()}),
            std::as_bytes(std::span{nonce->data(), nonce->size()}),
            std::as_bytes(std::span{ciphertext->data(), ciphertext->size()}),
            std::as_bytes(std::span{tag->data(), tag->size()}));
        if (!plaintext) {
            reportError(error, kf::makeError(kf::ErrorCode::Crypto, plaintext.error()));
            return KF_SDK_ERR_CRYPTO;
        }

        // The token reads "JWT:<the token>__OTP:<the seed>".
        if (!plaintext->starts_with(jwtPrefix)) {
            reportError(error, kf::makeError(kf::ErrorCode::Protocol,
                                             "The login payload does not start with JWT:."));
            return KF_SDK_ERR_PROTOCOL;
        }
        const auto otpAt = plaintext->find(otpSeparator);
        if (otpAt == std::string::npos) {
            reportError(error, kf::makeError(kf::ErrorCode::Protocol,
                                             "The login payload carries no OTP seed."));
            return KF_SDK_ERR_PROTOCOL;
        }

        client->name = std::string{name};
        client->jwt = plaintext->substr(jwtPrefix.size(), otpAt - jwtPrefix.size());
        client->otpSeed = plaintext->substr(otpAt + otpSeparator.size());

        if (out != nullptr) {
            copyString(out->name, sizeof(out->name), client->name);
            copyString(out->jwt, sizeof(out->jwt), client->jwt);
            copyString(out->otp_seed, sizeof(out->otp_seed), client->otpSeed);
        }
        return KF_SDK_OK;
    } catch (const std::bad_alloc&) {
        reportError(error, kf::makeError(kf::ErrorCode::OutOfMemory, "The SDK ran out of memory."));
        return KF_SDK_ERR_OUT_OF_MEMORY;
    } catch (const std::exception& e) {
        reportError(error, kf::makeError(kf::ErrorCode::Transport, e.what()));
        return KF_SDK_ERR_TRANSPORT;
    }
}

int kf_sdk_client_lobby_join(kf_sdk_client* client, kf_sdk_lobby_join* out, kf_sdk_error* error) {
    clearError(error);
    if (client == nullptr) {
        reportError(error, nullArgument());
        return KF_SDK_ERR_PROTOCOL;
    }

    try {
        if (!client->hasSession()) {
            reportError(error, kf::makeError(kf::ErrorCode::Unauthorised,
                                             "The client has no session - log in before joining."));
            return KF_SDK_ERR_UNAUTHORISED;
        }

        const nlohmann::json body{
            {"ChallengerName", client->name},
            {"IsReady", true}
        };

        // The request is a long poll: the server holds it until a match starts
        // or the wait runs out.
        const auto response = client->http->post(client->config.lobbyUrl, body.dump(),
                                                 "application/json", client->jwt);
        if (!response) {
            reportError(error, response.error());
            return statusOf(response.error().code);
        }

        const auto json = nlohmann::json::parse(response->body, nullptr, false);
        const bool success = !json.is_discarded() && json.value("success", false);
        const std::string message = json.is_discarded() ? "" : json.value("message", "");
        const std::string matchId = json.is_discarded() ? "" : json.value("matchId", "");
        const std::string opponent = json.is_discarded() ? "" : json.value("opponent", "");

        if (out != nullptr) {
            out->success = success ? 1 : 0;
            copyString(out->message, sizeof(out->message), message);
            copyString(out->match_id, sizeof(out->match_id), matchId);
            copyString(out->opponent, sizeof(out->opponent), opponent);
        }

        if (response->status < 200 || response->status >= 300) {
            reportError(error, httpError(response->status,
                                         message.empty() ? "The lobby refused the request."
                                                         : message));
            return statusOf(kf::errorCodeForStatus(response->status));
        }
        return KF_SDK_OK;
    } catch (const std::bad_alloc&) {
        reportError(error, kf::makeError(kf::ErrorCode::OutOfMemory, "The SDK ran out of memory."));
        return KF_SDK_ERR_OUT_OF_MEMORY;
    } catch (const std::exception& e) {
        reportError(error, kf::makeError(kf::ErrorCode::Transport, e.what()));
        return KF_SDK_ERR_TRANSPORT;
    }
}

int kf_sdk_client_lobby_status(kf_sdk_client* client, kf_sdk_lobby_status* out,
                               kf_sdk_error* error) {
    clearError(error);
    if (client == nullptr) {
        reportError(error, nullArgument());
        return KF_SDK_ERR_PROTOCOL;
    }

    try {
        const auto response = client->http->get(client->config.lobbyStatusUrl);
        if (!response) {
            reportError(error, response.error());
            return statusOf(response.error().code);
        }
        if (response->status < 200 || response->status >= 300) {
            reportError(error, httpError(response->status, "The lobby could not be read."));
            return statusOf(kf::errorCodeForStatus(response->status));
        }

        const auto json = nlohmann::json::parse(response->body, nullptr, false);
        if (json.is_discarded()) {
            reportError(error, kf::makeError(kf::ErrorCode::Protocol,
                                             "The lobby answer is not JSON."));
            return KF_SDK_ERR_PROTOCOL;
        }

        if (out != nullptr) {
            out->waiting_count = json.value("waitingCount", 0);

            const auto queue = json.value("queue", std::vector<std::string>{});
            out->queue_count = static_cast<int>(std::min<std::size_t>(queue.size(), 8));
            for (int i = 0; i < out->queue_count; ++i) {
                copyString(out->queue[i], sizeof(out->queue[i]), queue[static_cast<std::size_t>(i)]);
            }

            const auto players = json.value("players", std::vector<nlohmann::json>{});
            out->player_count = static_cast<int>(std::min<std::size_t>(players.size(), 16));
            for (int i = 0; i < out->player_count; ++i) {
                const auto& player = players[static_cast<std::size_t>(i)];
                auto& target = out->players[i];
                copyString(target.name, sizeof(target.name), player.value("name", ""));
                target.is_ready = player.value("isReady", false) ? 1 : 0;
                copyString(target.status, sizeof(target.status), player.value("status", ""));
                copyString(target.last_active, sizeof(target.last_active),
                           player.value("lastActive", ""));
                copyString(target.ready_since, sizeof(target.ready_since),
                           player.value("readySince", ""));
                copyString(target.avatar_url, sizeof(target.avatar_url),
                           player.value("avatarUrl", ""));
                copyString(target.match_id, sizeof(target.match_id), player.value("matchId", ""));
                copyString(target.opponent, sizeof(target.opponent), player.value("opponent", ""));
            }
        }
        return KF_SDK_OK;
    } catch (const std::bad_alloc&) {
        reportError(error, kf::makeError(kf::ErrorCode::OutOfMemory, "The SDK ran out of memory."));
        return KF_SDK_ERR_OUT_OF_MEMORY;
    } catch (const std::exception& e) {
        reportError(error, kf::makeError(kf::ErrorCode::Transport, e.what()));
        return KF_SDK_ERR_TRANSPORT;
    }
}

int kf_sdk_client_match_state(kf_sdk_client* client, const char* match_id,
                              kf_sdk_match_state* out, kf_sdk_error* error) {
    clearError(error);
    if (client == nullptr || match_id == nullptr) {
        reportError(error, nullArgument());
        return KF_SDK_ERR_PROTOCOL;
    }

    try {
        const auto response = client->http->get(client->config.matchStateUrlFor(match_id));
        if (!response) {
            reportError(error, response.error());
            return statusOf(response.error().code);
        }
        if (response->status < 200 || response->status >= 300) {
            reportError(error, httpError(response->status, "The match state could not be read."));
            return statusOf(kf::errorCodeForStatus(response->status));
        }

        const auto state = kf::parseMatchStateText(response->body);
        if (!state) {
            reportError(error, state.error());
            return statusOf(state.error().code);
        }

        if (out != nullptr) {
            copyState(*out, *state);
        }
        return KF_SDK_OK;
    } catch (const std::bad_alloc&) {
        reportError(error, kf::makeError(kf::ErrorCode::OutOfMemory, "The SDK ran out of memory."));
        return KF_SDK_ERR_OUT_OF_MEMORY;
    } catch (const std::exception& e) {
        reportError(error, kf::makeError(kf::ErrorCode::Transport, e.what()));
        return KF_SDK_ERR_TRANSPORT;
    }
}

int kf_sdk_client_open_stream(kf_sdk_client* client, const char* match_id, kf_sdk_stream** out,
                              kf_sdk_error* error) {
    clearError(error);
    if (client == nullptr || match_id == nullptr || out == nullptr) {
        reportError(error, nullArgument());
        return KF_SDK_ERR_PROTOCOL;
    }

    try {
        auto handle = std::make_unique<kf_sdk_stream>();
        handle->state = std::make_shared<StreamState>();
        handle->worker = std::thread{runStream, handle->state,
                                     client->config.matchStreamUrlFor(match_id)};
        *out = handle.release();
        return KF_SDK_OK;
    } catch (const std::bad_alloc&) {
        reportError(error, kf::makeError(kf::ErrorCode::OutOfMemory, "The SDK ran out of memory."));
        return KF_SDK_ERR_OUT_OF_MEMORY;
    } catch (const std::exception& e) {
        reportError(error, kf::makeError(kf::ErrorCode::Transport, e.what()));
        return KF_SDK_ERR_TRANSPORT;
    }
}

int kf_sdk_client_send_command(kf_sdk_client* client, int command, uint32_t seq,
                               kf_sdk_error* error) {
    clearError(error);
    if (client == nullptr) {
        reportError(error, nullArgument());
        return KF_SDK_ERR_PROTOCOL;
    }

    try {
        const auto parsed = commandOf(command);
        if (!parsed) {
            reportError(error, kf::makeError(kf::ErrorCode::Protocol,
                                             "The command number is not one of the five commands."));
            return KF_SDK_ERR_PROTOCOL;
        }

        const auto session = sessionOf(*client);
        if (!session) {
            reportError(error, session.error());
            return statusOf(session.error().code);
        }

        const auto sent = sendCommand(*client, session->first, session->second, *parsed, seq);
        if (!sent) {
            reportError(error, sent.error());
            return statusOf(sent.error().code);
        }
        return KF_SDK_OK;
    } catch (const std::bad_alloc&) {
        reportError(error, kf::makeError(kf::ErrorCode::OutOfMemory, "The SDK ran out of memory."));
        return KF_SDK_ERR_OUT_OF_MEMORY;
    } catch (const std::exception& e) {
        reportError(error, kf::makeError(kf::ErrorCode::Transport, e.what()));
        return KF_SDK_ERR_TRANSPORT;
    }
}

int kf_sdk_client_send_command_as(kf_sdk_client* client, const char* name,
                                  const char* otp_seed_or_code, int command, uint32_t seq,
                                  kf_sdk_error* error) {
    clearError(error);
    if (client == nullptr || name == nullptr || otp_seed_or_code == nullptr) {
        reportError(error, nullArgument());
        return KF_SDK_ERR_PROTOCOL;
    }

    try {
        const auto parsed = commandOf(command);
        if (!parsed) {
            reportError(error, kf::makeError(kf::ErrorCode::Protocol,
                                             "The command number is not one of the five commands."));
            return KF_SDK_ERR_PROTOCOL;
        }

        const auto sent = sendCommand(*client, name, otp_seed_or_code, *parsed, seq);
        if (!sent) {
            reportError(error, sent.error());
            return statusOf(sent.error().code);
        }
        return KF_SDK_OK;
    } catch (const std::bad_alloc&) {
        reportError(error, kf::makeError(kf::ErrorCode::OutOfMemory, "The SDK ran out of memory."));
        return KF_SDK_ERR_OUT_OF_MEMORY;
    } catch (const std::exception& e) {
        reportError(error, kf::makeError(kf::ErrorCode::Transport, e.what()));
        return KF_SDK_ERR_TRANSPORT;
    }
}

int kf_sdk_stream_next(kf_sdk_stream* stream, int timeout_ms, kf_sdk_frame* out,
                       kf_sdk_error* error) {
    clearError(error);
    if (stream == nullptr || out == nullptr) {
        reportError(error, nullArgument());
        return KF_SDK_ERR_PROTOCOL;
    }

    *out = kf_sdk_frame{};

    try {
        auto& state = *stream->state;
        std::unique_lock lock{state.mutex};

        const auto deadline =
            std::chrono::steady_clock::now() + std::chrono::milliseconds(timeout_ms);
        while (state.frames.empty() && !state.finished && !state.closed) {
            if (state.ready.wait_until(lock, deadline) == std::cv_status::timeout) {
                break;
            }
        }

        if (!state.frames.empty()) {
            const auto frame = state.frames.front();
            state.frames.pop_front();
            lock.unlock();
            copyFrame(*out, frame);
            return KF_SDK_OK;
        }

        if (state.closed) {
            reportError(error, kf::makeError(kf::ErrorCode::Timeout, "The stream was closed."));
            return KF_SDK_ERR_TIMEOUT;
        }

        if (state.finished) {
            if (!state.failure.empty()) {
                reportError(error, kf::makeError(kf::ErrorCode::Transport, state.failure,
                                                 state.failureStatus));
                return state.failureStatus > 0 ? KF_SDK_ERR_HTTP_STATUS : KF_SDK_ERR_TRANSPORT;
            }
            reportError(error, kf::makeError(kf::ErrorCode::Timeout, "The stream ended."));
            return KF_SDK_ERR_TIMEOUT;
        }

        // The wait expired without a frame.
        return KF_SDK_OK;
    } catch (const std::bad_alloc&) {
        reportError(error, kf::makeError(kf::ErrorCode::OutOfMemory, "The SDK ran out of memory."));
        return KF_SDK_ERR_OUT_OF_MEMORY;
    } catch (const std::exception& e) {
        reportError(error, kf::makeError(kf::ErrorCode::Transport, e.what()));
        return KF_SDK_ERR_TRANSPORT;
    }
}

int kf_sdk_stream_open_cb(kf_sdk_stream* stream, kf_sdk_frame_callback on_frame,
                          kf_sdk_error_callback on_error, void* user_data) {
    clearError(nullptr);
    if (stream == nullptr || on_frame == nullptr) {
        return KF_SDK_ERR_PROTOCOL;
    }

    try {
        auto& state = *stream->state;
        {
            std::lock_guard lock{state.mutex};
            state.onFrame = on_frame;
            state.onError = on_error;
            state.userData = user_data;
        }
        return KF_SDK_OK;
    } catch (const std::exception&) {
        return KF_SDK_ERR_TRANSPORT;
    }
}

void kf_sdk_stream_close(kf_sdk_stream* stream) {
    if (stream == nullptr) {
        return;
    }
    auto& state = *stream->state;
    {
        std::lock_guard lock{state.mutex};
        state.closed = true;
    }
    state.ready.notify_all();
}

void kf_sdk_stream_destroy(kf_sdk_stream* stream) {
    if (stream == nullptr) {
        return;
    }

    {
        auto& state = *stream->state;
        {
            std::lock_guard lock{state.mutex};
            state.closed = true;
        }
        state.ready.notify_all();
    }

    if (stream->worker.joinable()) {
        // The worker holds the state by a shared pointer, so a stream that is
        // still open may outlive its handle: the thread is left to finish on
        // its own rather than blocking the caller here.
        bool finished = false;
        {
            std::lock_guard lock{stream->state->mutex};
            finished = stream->state->finished;
        }
        if (finished) {
            stream->worker.join();
        } else {
            stream->worker.detach();
        }
    }
    delete stream;
}

int kf_sdk_match_state_to_json(const kf_sdk_match_state* state, char* buffer,
                               size_t buffer_size) {
    if (state == nullptr || buffer == nullptr || buffer_size == 0) {
        return 0;
    }

    try {
        const nlohmann::json json{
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
    } catch (...) {
        return 0;
    }
}

int kf_sdk_frame_to_json(const kf_sdk_frame* frame, char* buffer, size_t buffer_size) {
    if (frame == nullptr || buffer == nullptr || buffer_size == 0) {
        return 0;
    }

    try {
        const nlohmann::json json{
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
    } catch (...) {
        return 0;
    }
}

} // extern "C"
