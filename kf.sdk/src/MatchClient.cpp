#include "kf/sdk/MatchClient.hpp"

#include "kf/sdk/Models.hpp"
#include "kf/sdk/http/IHttpClient.hpp"

#include <format>

namespace kf {

    MatchClient::MatchClient(Config config, std::shared_ptr<http::IHttpClient> http)
        : _config(std::move(config)), _http(std::move(http))
    {
    }

    auto MatchClient::getStateJson(const std::string& matchId, bool roster) -> Result<std::string> {
        auto url = _config.matchStateUrlFor(matchId);
        if (roster) url += url.contains('?') ? "&roster=1" : "?roster=1";
        auto response = _http->get(url);
        if (!response) {
            return std::unexpected(response.error());
        }
        if (response->status < 200 || response->status >= 300) {
            return std::unexpected(makeError(errorCodeForStatus(response->status),
                                             std::format("Cannot read the match state (HTTP {}).",
                                                         response->status),
                                             response->status));
        }

        return std::move(response->body);
    }

    auto MatchClient::getState(const std::string& matchId) -> Result<MatchState> {
        const auto response = getStateJson(matchId, false);
        if (!response) return std::unexpected(response.error());
        const auto state = parseMatchStateText(*response);
        if (!state) {
            return std::unexpected(makeError(ErrorCode::Protocol,
                                             std::format("The match state is not valid: {}",
                                                         state.error().message)));
        }
        return *state;
    }

    auto MatchClient::openStream(const std::string& matchId,
                                 MatchStream::EventStreamFactory factory)
        -> Result<std::unique_ptr<MatchStream>>
    {
        return std::make_unique<MatchStream>(_config.matchStreamUrlFor(matchId),
                                             std::move(factory));
    }

} // namespace kf
