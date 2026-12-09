// The C ABI: the wrapper that turns the C++ objects into the plain structs
// and the status codes of the header.
//
// Nothing throws across the boundary: every call catches and reports.
//
// The client behind the ABI owns the session - the name, the bearer token and
// the OTP seed - so a caller that logged in can send a command without
// repeating its credentials.

#include "kf/sdk/c/kf_sdk.h"

#include "kf/sdk/Client.hpp"
#include "kf/sdk/Enums.hpp"
#include "kf/sdk/Error.hpp"
#include "kf/sdk/Models.hpp"

#include <algorithm>
#include <chrono>
#include <cstring>
#include <exception>
#include <memory>
#include <mutex>
#include <optional>
#include <string>
#include <thread>

#include <nlohmann/json.hpp>


namespace {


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

} // namespace

/// What the C side registered on a stream. The MatchStream's handlers hold it
/// by a shared pointer, so a caller that destroys the handle while the stream
/// is still open leaves the handlers with a valid, closed state.
struct StreamCallbacks {
    std::mutex mutex;
    bool closed{false};
    kf_sdk_frame_callback onFrame{nullptr};
    kf_sdk_error_callback onError{nullptr};
    void* userData{nullptr};
};

struct kf_sdk_client {
    /// The facade owns the configuration, the two transports and the session
    /// (name, bearer token, OTP seed). The ABI keeps no copy of any of them, so
    /// the protocol rules live in exactly one place.
    std::unique_ptr<kf::Client> facade;
};

struct kf_sdk_stream {
    /// The facade's stream: the reader thread, the queue and the end of it.
    std::shared_ptr<kf::MatchStream> stream;
    std::shared_ptr<StreamCallbacks> callbacks;
};

namespace {

    /// Wires the MatchStream's handlers to the C callbacks. The handlers run on
    /// the stream's own thread and never call into the caller after close.
    void bridgeCallbacks(kf::MatchStream& stream, const std::shared_ptr<StreamCallbacks>& callbacks) {
        stream.onFrame([callbacks](const kf::MatchEventFrame& frame) {
            kf_sdk_frame_callback callback = nullptr;
            void* userData = nullptr;
            {
                std::lock_guard lock{callbacks->mutex};
                if (callbacks->closed) {
                    return;
                }
                callback = callbacks->onFrame;
                userData = callbacks->userData;
            }
            if (callback == nullptr) {
                return;
            }
            try {
                kf_sdk_frame copy{};
                copyFrame(copy, frame);
                callback(&copy, userData);
            } catch (...) {
                // Nothing may escape into the reader thread.
            }
        });

        stream.onFinish([callbacks](const std::optional<kf::Error>& failure) {
            if (!failure) {
                return;   // a clean end is reported by the poll, not as an error
            }
            kf_sdk_error_callback callback = nullptr;
            void* userData = nullptr;
            {
                std::lock_guard lock{callbacks->mutex};
                if (callbacks->closed) {
                    return;
                }
                callback = callbacks->onError;
                userData = callbacks->userData;
            }
            if (callback == nullptr) {
                return;
            }
            try {
                kf_sdk_error error{};
                reportError(&error, *failure);
                callback(&error, userData);
            } catch (...) {
            }
        });
    }

} // namespace

extern "C" {

int kf_sdk_abi_version(void) {
    return 2;
}

kf_sdk_client* kf_sdk_client_create(const kf_sdk_config* config, kf_sdk_error* error) {
    clearError(error);
    try {
        kf::Config sdkConfig;
        if (config != nullptr) {
            // The C config carries the base URL and the UDP target; the
            // endpoints are derived from the base again.
            const std::string base{config->base_url};
            if (!base.empty()) {
                sdkConfig = kf::Config{base};
            }
            const std::string host{config->udp_host};
            if (!host.empty()) {
                sdkConfig.udpHost = host;
            }
            if (config->udp_port > 0) {
                sdkConfig.udpPort = config->udp_port;
            }
        }

        // The facade owns the transports and the session from here on.
        auto client = std::make_unique<kf_sdk_client>();
        client->facade = std::make_unique<kf::Client>(std::move(sdkConfig));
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
        const auto created = client->facade->createChallenger(name, secret);
        if (!created) {
            reportError(error, created.error());
            return statusOf(created.error().code);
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
        const auto session = client->facade->login(name, secret);
        if (!session) {
            reportError(error, session.error());
            return statusOf(session.error().code);
        }
        if (out != nullptr) {
            *out = {};
            copyString(out->name, session->name);
            copyString(out->jwt, session->jwt);
            copyString(out->otp_seed, session->otpSeed);
            copyString(out->udp_host, session->udpHost);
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

} // extern "C"

static int duelCall(kf_sdk_error* error, auto action) {
    clearError(error);
    try {
        auto result = action();
        if (result) return KF_SDK_OK;
        reportError(error, result.error());
        return statusOf(result.error().code);
    } catch (const std::bad_alloc&) {
        reportError(error, kf::makeError(kf::ErrorCode::OutOfMemory, "The SDK ran out of memory."));
        return KF_SDK_ERR_OUT_OF_MEMORY;
    } catch (const std::exception& exception) {
        reportError(error, kf::makeError(kf::ErrorCode::Transport, exception.what()));
        return KF_SDK_ERR_TRANSPORT;
    }
}

static void copyDuel(kf_sdk_open_duel& target, const kf::OpenDuel& duel) {
    target = {};
    copyString(target.id, duel.id);
    copyString(target.challenger, duel.challenger);
    copyString(target.opened_at, duel.openedAt);
}

extern "C" {

int kf_sdk_client_duel_list(kf_sdk_client* client, kf_sdk_open_duel** out, size_t* count, kf_sdk_error* error) {
    return duelCall(error, [&]() -> kf::Result<void> {
        if (!client || !out || !count) return std::unexpected(nullArgument());
        *out = nullptr;
        *count = 0;
        auto duels = client->facade->listDuels();
        if (!duels) return std::unexpected(duels.error());
        if (duels->empty()) return {};
        auto entries = std::make_unique<kf_sdk_open_duel[]>(duels->size());
        for (size_t index = 0; index < duels->size(); ++index) copyDuel(entries[index], (*duels)[index]);
        *count = duels->size();
        *out = entries.release();
        return {};
    });
}

void kf_sdk_duel_list_free(kf_sdk_open_duel* duels) { delete[] duels; }

int kf_sdk_client_duel_open(kf_sdk_client* client, kf_sdk_open_duel* out, kf_sdk_error* error) {
    return duelCall(error, [&]() -> kf::Result<void> {
        if (!client || !out) return std::unexpected(nullArgument());
        auto duel = client->facade->openDuel();
        if (!duel) return std::unexpected(duel.error());
        copyDuel(*out, *duel);
        return {};
    });
}

static int enterDuel(kf_sdk_client* client, const char* id, kf_sdk_lobby_join* out, kf_sdk_error* error, bool wait) {
    return duelCall(error, [&]() -> kf::Result<void> {
        if (!client || !id || !out) return std::unexpected(nullArgument());
        auto joined = wait ? client->facade->waitForDuel(id) : client->facade->joinDuel(id);
        if (!joined) return std::unexpected(joined.error());
        *out = {};
        out->success = joined->success ? 1 : 0;
        copyString(out->message, joined->message);
        copyString(out->match_id, joined->matchId);
        copyString(out->opponent, joined->opponent);
        return {};
    });
}

int kf_sdk_client_duel_join(kf_sdk_client* client, const char* id, kf_sdk_lobby_join* out, kf_sdk_error* error) {
    return enterDuel(client, id, out, error, false);
}

int kf_sdk_client_duel_wait(kf_sdk_client* client, const char* id, kf_sdk_lobby_join* out, kf_sdk_error* error) {
    return enterDuel(client, id, out, error, true);
}

static int joinQueue(kf_sdk_client* client, kf_sdk_lobby_join* out, kf_sdk_error* error, bool freeForAll, bool ready) {
    clearError(error);
    if (client == nullptr) {
        reportError(error, nullArgument());
        return KF_SDK_ERR_PROTOCOL;
    }

    try {
        const auto joined = freeForAll ? client->facade->joinFreeForAll(ready) : client->facade->joinLobby();
        if (!joined) {
            reportError(error, joined.error());
            return statusOf(joined.error().code);
        }
        if (out != nullptr) {
            *out = {};
            out->success = joined->success ? 1 : 0;
            copyString(out->message, joined->message);
            copyString(out->match_id, joined->matchId);
            copyString(out->opponent, joined->opponent);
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
    return joinQueue(client, out, error, false, true);
}

int kf_sdk_client_4ffa_join(kf_sdk_client* client, int ready, kf_sdk_lobby_join* out, kf_sdk_error* error) {
    return joinQueue(client, out, error, true, ready != 0);
}

int kf_sdk_client_match_roster_json(kf_sdk_client* client, const char* match_id, char** out, kf_sdk_error* error) {
    clearError(error);
    if (out != nullptr) *out = nullptr;
    if (client == nullptr || match_id == nullptr || out == nullptr) {
        reportError(error, nullArgument());
        return KF_SDK_ERR_PROTOCOL;
    }
    try {
        auto json = client->facade->matchRosterJson(match_id);
        if (!json) {
            reportError(error, json.error());
            return statusOf(json.error().code);
        }
        auto buffer = std::make_unique<char[]>(json->size() + 1);
        std::memcpy(buffer.get(), json->c_str(), json->size() + 1);
        *out = buffer.release();
        return KF_SDK_OK;
    } catch (const std::bad_alloc&) {
        reportError(error, kf::makeError(kf::ErrorCode::OutOfMemory, "The SDK ran out of memory."));
        return KF_SDK_ERR_OUT_OF_MEMORY;
    } catch (const std::exception& exception) {
        reportError(error, kf::makeError(kf::ErrorCode::Transport, exception.what()));
        return KF_SDK_ERR_TRANSPORT;
    }
}

void kf_sdk_match_roster_json_free(char* json) {
    delete[] json;
}

int kf_sdk_client_lobby_status(kf_sdk_client* client, kf_sdk_lobby_status* out,
                               kf_sdk_error* error) {
    clearError(error);
    if (client == nullptr) {
        reportError(error, nullArgument());
        return KF_SDK_ERR_PROTOCOL;
    }

    try {
        const auto lobby = client->facade->lobbyStatus();
        if (!lobby) {
            reportError(error, lobby.error());
            return statusOf(lobby.error().code);
        }
        if (out != nullptr) {
            *out = {};
            out->waiting_count = lobby->waitingCount;
            out->queue_count = static_cast<int>(std::min<std::size_t>(lobby->queue.size(), 8));
            for (int i = 0; i < out->queue_count; ++i) {
                copyString(out->queue[i], lobby->queue[i]);
            }
            out->player_count = static_cast<int>(std::min<std::size_t>(lobby->players.size(), 16));
            for (int i = 0; i < out->player_count; ++i) {
                const auto& player = lobby->players[i];
                auto& target = out->players[i];
                copyString(target.name, player.name);
                target.is_ready = player.isReady ? 1 : 0;
                copyString(target.status, player.status);
                copyString(target.last_active, player.lastActive);
                copyString(target.ready_since, player.readySince);
                copyString(target.avatar_url, player.avatarUrl);
                copyString(target.match_id, player.matchId);
                copyString(target.opponent, player.opponent);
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
        const auto state = client->facade->matchState(match_id);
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
        auto opened = client->facade->openStream(match_id);
        if (!opened) {
            reportError(error, opened.error());
            return statusOf(opened.error().code);
        }

        auto handle = std::make_unique<kf_sdk_stream>();
        handle->stream = std::shared_ptr<kf::MatchStream>(std::move(*opened));
        handle->callbacks = std::make_shared<StreamCallbacks>();
        bridgeCallbacks(*handle->stream, handle->callbacks);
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

        const auto sent = client->facade->sendCommand(*parsed, seq);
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

        const auto sent = client->facade->sendCommandAs(name, otp_seed_or_code, *parsed, seq);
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
        {
            std::lock_guard lock{stream->callbacks->mutex};
            if (stream->callbacks->closed) {
                reportError(error, kf::makeError(kf::ErrorCode::Timeout, "The stream was closed."));
                return KF_SDK_ERR_TIMEOUT;
            }
        }

        const auto polled = stream->stream->poll(std::chrono::milliseconds(std::max(timeout_ms, 0)));
        if (!polled) {
            // The stream ended badly: the facade's error says why.
            reportError(error, polled.error());
            return statusOf(polled.error().code);
        }
        if (polled->has_value()) {
            copyFrame(*out, **polled);
            return KF_SDK_OK;
        }
        if (stream->stream->finished()) {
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
        auto& callbacks = *stream->callbacks;
        {
            std::lock_guard lock{callbacks.mutex};
            callbacks.onFrame = on_frame;
            callbacks.onError = on_error;
            callbacks.userData = user_data;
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
    // Closing only silences the callbacks and the poll: the reader thread of
    // the MatchStream may be blocked on the network, and joining it here would
    // block the caller for as long as the server keeps the connection open.
    std::lock_guard lock{stream->callbacks->mutex};
    stream->callbacks->closed = true;
}

void kf_sdk_stream_destroy(kf_sdk_stream* stream) {
    if (stream == nullptr) {
        return;
    }

    kf_sdk_stream_close(stream);

    auto matchStream = std::move(stream->stream);
    delete stream;

    if (matchStream && !matchStream->finished()) {
        // The MatchStream's destructor joins its reader thread, which may wait
        // on the network. A detached thread takes the last reference, so the
        // caller is never blocked and the reader is joined once the transfer
        // ends.
        try {
            std::thread([owned = std::move(matchStream)]() mutable { owned.reset(); }).detach();
        } catch (...) {
            // Out of threads: fall back to destroying it here.
        }
    }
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
