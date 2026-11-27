// The configuration of the SDK: where the API lives and where the game
// protocol listens.
//
// The URLs are absolute, not paths below a base: the endpoints are the
// API's own (ApiMap.cs on the server), and a caller that overrides one of
// them - the desktop client does - must be able to point it anywhere.

#ifndef KF_SDK_CONFIG_HPP
#define KF_SDK_CONFIG_HPP

#include <string>

namespace kf {

    struct Config {
        std::string baseUrl{"http://localhost:5000/api"};
        std::string udpHost{"127.0.0.1"};
        int udpPort{5050};

        std::string publicKeyUrl;
        std::string loginUrl;
        std::string challengerUrl;
        std::string lobbyUrl;
        std::string lobbyStatusUrl;
        std::string matchStateUrl;   // holds the literal "{id}"
        std::string matchStreamUrl;  // holds the literal "{id}"

        /// Derives every endpoint from the development base URL.
        Config();

        /// Derives every endpoint from another base URL.
        explicit Config(std::string baseUrl);

        /// The match state URL of one match.
        [[nodiscard]] auto matchStateUrlFor(const std::string& matchId) const -> std::string;

        /// The event stream URL of one match.
        [[nodiscard]] auto matchStreamUrlFor(const std::string& matchId) const -> std::string;

    private:
        void deriveEndpoints();
    };

} // namespace kf

#endif // KF_SDK_CONFIG_HPP
