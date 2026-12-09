// The lobby: the long poll that waits for an opponent, and the status of the
// queue.

#ifndef KF_SDK_LOBBYCLIENT_HPP
#define KF_SDK_LOBBYCLIENT_HPP

#include "kf/sdk/Config.hpp"
#include "kf/sdk/Error.hpp"
#include "kf/sdk/Models.hpp"

#include <memory>
#include <string>
#include <string_view>

namespace kf {

    struct OpenDuel {
        std::string id;
        std::string challenger;
        std::string openedAt;
    };

    namespace http {
        class IHttpClient;
    }

    class LobbyClient {
    public:
        LobbyClient(Config config, std::shared_ptr<http::IHttpClient> http);

        /// Marks the challenger ready (or unready) and, when ready, waits for an
        /// opponent. The server holds the request for up to 60 seconds; when
        /// nobody opposed in time it answers with a timeout and the challenger
        /// stays in the queue.
        ///
        /// The caller is the token, not the body: the body may only repeat the
        /// challenger's own name.
        Result<LobbyJoin> join(const AuthSession& session, bool isReady = true);

        /// The same long poll for a caller that only has a bearer token - the
        /// client's `ready <name> <jwt>` command.
        Result<LobbyJoin> joinWithToken(std::string_view jwt, bool isReady = true);
        Result<LobbyJoin> joinQueue(std::string_view jwt, bool isReady, bool freeForAll);

        /// The challengers waiting in the lobby.
        Result<LobbyStatus> status();
        Result<std::vector<OpenDuel>> listDuels();
        Result<OpenDuel> openDuel(std::string_view jwt);
        Result<LobbyJoin> enterDuel(std::string_view jwt, std::string_view id, bool wait);

    private:
        Config _config;
        std::shared_ptr<http::IHttpClient> _http;
    };

} // namespace kf

#endif // KF_SDK_LOBBYCLIENT_HPP
