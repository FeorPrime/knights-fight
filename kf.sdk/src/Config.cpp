#include "kf/sdk/Config.hpp"

#include <utility>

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
