// Reads the state of a match and parses the frames of its event stream. The
// endpoint URLs come from the configuration - the templates hold an "{id}"
// placeholder that the service fills with the match id.

#ifndef KF_CLIENT_MATCHSERVICE_H
#define KF_CLIENT_MATCHSERVICE_H

#include "cfg/AppConfig.h"
#include "kf/sdk/http/IHttpClient.hpp"
#include "kf/sdk/Models.hpp"

#include <expected>
#include <memory>
#include <string>

namespace services {

    /// Reads the state of a match and parses the frames of its event stream.
    class MatchService {
    public:
        MatchService(std::shared_ptr<kf::http::IHttpClient> http, cfg::AppConfig cfg);

        /// The current state of a match.
        [[nodiscard]] auto getState(const std::string& matchId)
            -> std::expected<kf::MatchState, std::string>;

        /// Parses one frame of the match event stream.
        [[nodiscard]] static auto parseFrame(const std::string& json)
            -> std::expected<kf::MatchEventFrame, std::string>;

        /// The URL of the event stream of a match.
        [[nodiscard]] auto streamUrl(const std::string& matchId) const -> std::string;

    private:
        /// Replaces the "{id}" placeholder of an endpoint template.
        [[nodiscard]] static auto withId(std::string url, const std::string& matchId)
            -> std::string;

        std::shared_ptr<kf::http::IHttpClient> http_;
        cfg::AppConfig cfg_;
    };

} // namespace services

#endif //KF_CLIENT_MATCHSERVICE_H
