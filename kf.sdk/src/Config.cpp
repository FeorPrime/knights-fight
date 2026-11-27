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

    Config::Config(std::string baseUrl) : baseUrl_(std::move(baseUrl)) {
        deriveEndpoints();
    }

    auto Config::baseUrl() const -> const std::string& {
        return baseUrl_;
    }

    void Config::setBaseUrl(std::string baseUrl) {
        baseUrl_ = std::move(baseUrl);
        deriveEndpoints();
    }

    void Config::deriveEndpoints() {
        publicKeyUrl = baseUrl_ + "/auth/public-key";
        loginUrl = baseUrl_ + "/auth/login";
        challengerUrl = baseUrl_ + "/challenger";
        lobbyUrl = baseUrl_ + "/lobby";
        lobbyStatusUrl = baseUrl_ + "/lobby/status";
        matchStateUrl = baseUrl_ + "/match/{id}/state";
        matchStreamUrl = baseUrl_ + "/match/{id}/stream";
    }

    auto Config::matchStateUrlFor(const std::string& matchId) const -> std::string {
        return withId(matchStateUrl, matchId);
    }

    auto Config::matchStreamUrlFor(const std::string& matchId) const -> std::string {
        return withId(matchStreamUrl, matchId);
    }

} // namespace kf
