#include "kf/sdk/LobbyClient.hpp"

#include "kf/sdk/http/IHttpClient.hpp"

#include <format>
#include <regex>
#include <nlohmann/json.hpp>

namespace kf {

    namespace {
        /// The API sends null for a field a challenger does not have (the match
        /// of a player who is not fighting). A null, a missing field and a
        /// value of another type all read as the empty string: json::value()
        /// would throw on them instead.
        auto stringField(const nlohmann::json& json, const char* key) -> std::string {
            if (!json.is_object()) {
                return {};
            }
            const auto field = json.find(key);
            return field != json.end() && field->is_string()
                ? field->get<std::string>()
                : std::string{};
        }

        auto intField(const nlohmann::json& json, const char* key) -> int {
            if (!json.is_object()) {
                return 0;
            }
            const auto field = json.find(key);
            return field != json.end() && field->is_number_integer()
                ? field->get<int>()
                : 0;
        }

        template<class Response>
        auto duelPayload(const Response& response) -> Result<nlohmann::json> {
            if (!response) return std::unexpected(response.error());
            auto json = nlohmann::json::parse(response->body, nullptr, false);
            if (response->status < 200 || response->status >= 300) {
                auto message = stringField(json, "message");
                return std::unexpected(makeError(errorCodeForStatus(response->status), message.empty()
                    ? std::format("Duel request failed (HTTP {}).", response->status) : message, response->status));
            }
            if (json.is_discarded()) return std::unexpected(makeError(ErrorCode::Protocol, "Invalid duel JSON."));
            return json;
        }

        auto readDuel(const nlohmann::json& json) -> Result<OpenDuel> {
            OpenDuel duel{stringField(json, "id"), stringField(json, "challenger"), stringField(json, "openedAt")};
            if (duel.id.empty() || duel.challenger.empty() || duel.openedAt.empty())
                return std::unexpected(makeError(ErrorCode::Protocol, "Incomplete open duel."));
            return duel;
        }
    } // namespace

    LobbyClient::LobbyClient(Config config, std::shared_ptr<http::IHttpClient> http)
        : _config(std::move(config)), _http(std::move(http))
    {
    }

    auto LobbyClient::join(const AuthSession& session, bool isReady) -> Result<LobbyJoin> {
        return joinWithToken(session.jwt, isReady);
    }

    auto LobbyClient::joinWithToken(std::string_view jwt, bool isReady) -> Result<LobbyJoin> {
        return joinQueue(jwt, isReady, false);
    }

    auto LobbyClient::joinQueue(std::string_view jwt, bool isReady, bool freeForAll) -> Result<LobbyJoin> {
        // The API deserializes the body with camelCase property names. The
        // challenger is the token, so the body carries only the ready flag.
        nlohmann::json body{
            {"isReady", isReady}
        };
        if (freeForAll) body["mode"] = "4ffa";

        const auto response = _http->post(_config.lobbyUrl, body.dump(), "application/json", jwt);
        if (!response) {
            return std::unexpected(response.error());
        }

        const auto parsed = nlohmann::json::parse(response->body, nullptr, false);
        const std::string message = parsed.is_discarded()
            ? std::format("The lobby answered with HTTP {} and no JSON.", response->status)
            : stringField(parsed, "message");

        if (response->status < 200 || response->status >= 300) {
            return std::unexpected(makeError(errorCodeForStatus(response->status),
                                             message.empty()
                                                 ? std::format("The lobby answered with HTTP {}.",
                                                               response->status)
                                                 : message,
                                             response->status));
        }

        LobbyJoin joined;
        if (!parsed.is_object() || !parsed.contains("success") || !parsed["success"].is_boolean())
            return std::unexpected(makeError(ErrorCode::Protocol, "Invalid lobby response."));
        joined.success = parsed["success"].get<bool>();
        joined.message = message;
        joined.matchId = stringField(parsed, "matchId");
        joined.opponent = stringField(parsed, "opponent");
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
        status.waitingCount = intField(parsed, "waitingCount");
        if (parsed.contains("queue") && parsed["queue"].is_array()) {
            for (const auto& queued : parsed["queue"]) {
                if (queued.is_string()) {
                    status.queue.push_back(queued.get<std::string>());
                }
            }
        }
        if (parsed.contains("players") && parsed["players"].is_array()) {
            for (const auto& player : parsed["players"]) {
                LobbyPlayer entry;
                entry.name = stringField(player, "name");
                entry.isReady = player.is_object() && player.value("isReady", false);
                entry.status = stringField(player, "status");
                entry.lastActive = stringField(player, "lastActive");
                entry.readySince = stringField(player, "readySince");
                entry.avatarUrl = stringField(player, "avatarUrl");
                entry.matchId = stringField(player, "matchId");
                entry.opponent = stringField(player, "opponent");
                status.players.push_back(std::move(entry));
            }
        }
        return status;
    }

    auto LobbyClient::listDuels() -> Result<std::vector<OpenDuel>> {
        auto json = duelPayload(_http->get(_config.baseUrl() + "/duel"));
        if (!json) return std::unexpected(json.error());
        if (!json->is_array()) return std::unexpected(makeError(ErrorCode::Protocol, "Expected a duel list."));
        std::vector<OpenDuel> duels;
        duels.reserve(json->size());
        for (const auto& row : *json) {
            auto duel = readDuel(row);
            if (!duel) return std::unexpected(duel.error());
            duels.push_back(std::move(*duel));
        }
        return duels;
    }

    auto LobbyClient::openDuel(std::string_view jwt) -> Result<OpenDuel> {
        auto json = duelPayload(_http->post(_config.baseUrl() + "/duel", "", "application/json", jwt));
        if (!json) return std::unexpected(json.error());
        return readDuel(*json);
    }

    auto LobbyClient::enterDuel(std::string_view jwt, std::string_view id, bool wait) -> Result<LobbyJoin> {
        static const std::regex guid("[0-9a-fA-F]{8}(-[0-9a-fA-F]{4}){3}-[0-9a-fA-F]{12}");
        if (!std::regex_match(id.begin(), id.end(), guid))
            return std::unexpected(makeError(ErrorCode::Protocol, "Expected a duel UUID."));
        auto json = duelPayload(_http->post(_config.baseUrl() + "/duel/" + std::string(id) + (wait ? "/wait" : "/join"),
                                          "", "application/json", jwt));
        if (!json) return std::unexpected(json.error());
        const auto match = stringField(*json, "matchId");
        const auto opponent = stringField(*json, "opponent");
        if (match.empty() || opponent.empty())
            return std::unexpected(makeError(ErrorCode::Protocol, "Duel response is missing its match or opponent."));
        return LobbyJoin{true, stringField(*json, "message"), match, opponent};
    }

} // namespace kf
