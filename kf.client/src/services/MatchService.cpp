#include "services/MatchService.h"

#include <format>

namespace services {

    MatchService::MatchService(std::shared_ptr<kf::http::IHttpClient> http, cfg::AppConfig cfg)
        : http_(std::move(http)), cfg_(std::move(cfg)) {}

    auto MatchService::getState(const std::string& matchId)
        -> std::expected<kf::MatchState, std::string> {
        auto response = http_->get(withId(cfg_.matchStateUrl, matchId));
        if (!response) return std::unexpected(response.error().message);

        if (response->status < 200 || response->status >= 300) {
            return std::unexpected(
                std::format("Cannot read the match state (HTTP {}).", response->status));
        }

        // The SDK owns the parsing of a match state, so the wire shape is
        // known in one place only.
        auto state = kf::parseMatchStateText(response->body);
        if (!state) return std::unexpected(state.error().message);
        return *state;
    }

    auto MatchService::parseFrame(const std::string& json)
        -> std::expected<kf::MatchEventFrame, std::string> {
        auto frame = kf::parseMatchEventFrameText(json);
        if (!frame) return std::unexpected(frame.error().message);
        return *frame;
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
