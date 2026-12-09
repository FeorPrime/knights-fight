// The entry point of the SDK.
//
// A bot logs in once and then fights, so the facade owns the configuration,
// the transports and the session. The clients behind it stay public for a
// caller who wants a different composition.

#ifndef KF_SDK_CLIENT_HPP
#define KF_SDK_CLIENT_HPP

#include "kf/sdk/AuthClient.hpp"
#include "kf/sdk/CommandClient.hpp"
#include "kf/sdk/Config.hpp"
#include "kf/sdk/Enums.hpp"
#include "kf/sdk/LobbyClient.hpp"
#include "kf/sdk/MatchClient.hpp"
#include "kf/sdk/MatchStream.hpp"
#include "kf/sdk/Models.hpp"

#include <cstdint>
#include <memory>
#include <optional>
#include <string>
#include <string_view>

namespace kf {

    namespace http {
        class IHttpClient;
    }

    namespace udp {
        class IUdpClient;
    }

    class Client {
    public:
        explicit Client(Config config,
                        std::shared_ptr<http::IHttpClient> http = nullptr,
                        std::shared_ptr<udp::IUdpClient> udp = nullptr);

        /// Registers a challenger. Returns the id the server gave it.
        Result<std::string> createChallenger(const std::string& name, const std::string& secret);

        /// The full handshake. The session is kept for the commands and for
        /// the lobby.
        Result<AuthSession> login(const std::string& name, const std::string& secret);

        /// Marks the challenger ready (or unready) and waits for an opponent.
        Result<LobbyJoin> joinLobby(bool isReady = true);
        Result<LobbyJoin> joinFreeForAll(bool isReady = true);

        /// The same request for a caller that only has a bearer token.
        Result<LobbyJoin> joinLobbyWithToken(std::string_view jwt, bool isReady = true);

        /// The challengers waiting in the lobby.
        Result<LobbyStatus> lobbyStatus();
        Result<std::vector<OpenDuel>> listDuels();
        Result<OpenDuel> openDuel();
        Result<LobbyJoin> joinDuel(std::string_view id);
        Result<LobbyJoin> waitForDuel(std::string_view id);

        /// The current state of a match.
        Result<MatchState> matchState(const std::string& matchId);
        Result<std::string> matchRosterJson(const std::string& matchId);

        /// Opens the event stream of a match.
        Result<std::unique_ptr<MatchStream>> openStream(
            const std::string& matchId,
            MatchStream::EventStreamFactory factory = {});

        /// Sends one command as the logged-in challenger.
        Result<size_t> sendCommand(Command command, uint32_t sequenceNumber = 1);

        /// Sends one command as any challenger, given its seed or a code.
        Result<size_t> sendCommandAs(const std::string& challengerName,
                                     const std::string& otpSeedOrCode,
                                     Command command,
                                     uint32_t sequenceNumber = 1);

        /// The session of the last successful login.
        [[nodiscard]] const std::optional<AuthSession>& session() const;

    private:
        Config _config;
        std::shared_ptr<http::IHttpClient> _http;
        std::shared_ptr<udp::IUdpClient> _udp;
        std::optional<AuthSession> _session;
        std::unique_ptr<AuthClient> _auth;
        std::unique_ptr<LobbyClient> _lobby;
        std::unique_ptr<MatchClient> _match;
        std::unique_ptr<CommandClient> _commands;
    };

} // namespace kf

#endif // KF_SDK_CLIENT_HPP
