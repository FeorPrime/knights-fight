// The match: its state, and the stream of its turns.

#ifndef KF_SDK_MATCHCLIENT_HPP
#define KF_SDK_MATCHCLIENT_HPP

#include "kf/sdk/Config.hpp"
#include "kf/sdk/Error.hpp"
#include "kf/sdk/MatchStream.hpp"
#include "kf/sdk/Models.hpp"

#include <memory>
#include <string>

namespace kf {

    namespace http {
        class IHttpClient;
    }

    class MatchClient {
    public:
        MatchClient(Config config, std::shared_ptr<http::IHttpClient> http);

        /// The current state of a match.
        Result<MatchState> getState(const std::string& matchId);
        Result<std::string> getStateJson(const std::string& matchId, bool roster);

        /// Opens the event stream of a match. The caller owns the stream.
        Result<std::unique_ptr<MatchStream>> openStream(
            const std::string& matchId,
            MatchStream::EventStreamFactory factory = {});

    private:
        Config _config;
        std::shared_ptr<http::IHttpClient> _http;
    };

} // namespace kf

#endif // KF_SDK_MATCHCLIENT_HPP
