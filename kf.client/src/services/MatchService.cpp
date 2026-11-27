#include "services/MatchService.h"

#include <format>
#include <nlohmann/json.hpp>

namespace services {

    MatchService::MatchService(std::shared_ptr<http::IHttpClient> http, cfg::AppConfig cfg)
        : http_(std::move(http)), cfg_(std::move(cfg)) {}

    auto MatchService::getState(const std::string& matchId)
        -> std::expected<models::MatchState, std::string> {
        auto response = http_->get(withId(cfg_.matchStateUrl, matchId));
        if (!response) return std::unexpected(response.error());

        if (response->status < 200 || response->status >= 300) {
            return std::unexpected(
                std::format("Cannot read the match state (HTTP {}).", response->status));
        }

        try {
            auto parsed = nlohmann::json::parse(response->body);
            models::MatchState state;
            parsed.get_to(state);
            return state;
        } catch (const std::exception& e) {
            return std::unexpected(std::format("The match state is not valid JSON: {}", e.what()));
        }
    }

    auto MatchService::parseFrame(const std::string& json)
        -> std::expected<models::MatchEventFrame, std::string> {
        try {
            auto parsed = nlohmann::json::parse(json);
            models::MatchEventFrame frame;
            parsed.get_to(frame);
            return frame;
        } catch (const std::exception& e) {
            return std::unexpected(std::format("The event frame is not valid JSON: {}", e.what()));
        }
    }

    auto MatchService::streamUrl(const std::string& matchId) const -> std::string {
        return withId(cfg_.matchStreamUrl, matchId);
    }

    auto MatchService::withId(std::string url, const std::string& matchId) -> std::string {
        // The template holds a literal "{id}" - std::format would read that as a
        // named argument and throw, so the placeholder is replaced by hand.
        const auto placeholder = url.find("{id}");
        if (placeholder == std::string::npos) {
            return url;
        }
        url.replace(placeholder, 4, matchId);
        return url;
    }

} // namespace services
