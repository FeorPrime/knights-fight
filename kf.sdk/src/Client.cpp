#include "kf/sdk/Client.hpp"

#include "kf/sdk/http/CprHttpClient.hpp"
#include "kf/sdk/udp/UdpClient.hpp"

namespace kf {

    Client::Client(Config config,
                   std::shared_ptr<http::IHttpClient> http,
                   std::shared_ptr<udp::IUdpClient> udp)
        : _config(std::move(config)),
          _http(http ? std::move(http) : std::make_shared<http::CprHttpClient>()),
          _udp(udp ? std::move(udp) : std::make_shared<udp::UdpClient>())
    {
        _auth = std::make_unique<AuthClient>(_config, _http);
        _lobby = std::make_unique<LobbyClient>(_config, _http);
        _match = std::make_unique<MatchClient>(_config, _http);
        _commands = std::make_unique<CommandClient>(_config, _udp);
    }

    auto Client::createChallenger(const std::string& name, const std::string& secret)
        -> Result<std::string>
    {
        return _auth->createChallenger(name, secret);
    }

    auto Client::login(const std::string& name, const std::string& secret) -> Result<AuthSession> {
        auto session = _auth->login(name, secret);
        if (!session) {
            return std::unexpected(session.error());
        }
        _session = *session;
        _commands->setUdpHost(_session->udpHost);
        return *session;
    }

    auto Client::joinLobby(bool isReady) -> Result<LobbyJoin> {
        if (!_session) {
            return std::unexpected(makeError(ErrorCode::Unauthorised,
                                             "There is no session - log in first."));
        }
        return _lobby->join(*_session, isReady);
    }

    auto Client::joinLobbyWithToken(std::string_view jwt, bool isReady) -> Result<LobbyJoin> {
        return _lobby->joinWithToken(jwt, isReady);
    }

    auto Client::joinFreeForAll(bool isReady) -> Result<LobbyJoin> {
        if (!_session) return std::unexpected(makeError(ErrorCode::Unauthorised, "Log in first."));
        return _lobby->joinQueue(_session->jwt, isReady, true);
    }

    auto Client::lobbyStatus() -> Result<LobbyStatus> {
        return _lobby->status();
    }

    auto Client::listDuels() -> Result<std::vector<OpenDuel>> { return _lobby->listDuels(); }

    auto Client::openDuel() -> Result<OpenDuel> {
        if (!_session) return std::unexpected(makeError(ErrorCode::Unauthorised, "Log in first."));
        return _lobby->openDuel(_session->jwt);
    }

    auto Client::joinDuel(std::string_view id) -> Result<LobbyJoin> {
        if (!_session) return std::unexpected(makeError(ErrorCode::Unauthorised, "Log in first."));
        return _lobby->enterDuel(_session->jwt, id, false);
    }

    auto Client::waitForDuel(std::string_view id) -> Result<LobbyJoin> {
        if (!_session) return std::unexpected(makeError(ErrorCode::Unauthorised, "Log in first."));
        return _lobby->enterDuel(_session->jwt, id, true);
    }

    auto Client::matchState(const std::string& matchId) -> Result<MatchState> {
        return _match->getState(matchId);
    }

    auto Client::matchRosterJson(const std::string& matchId) -> Result<std::string> {
        return _match->getStateJson(matchId, true);
    }

    auto Client::openStream(const std::string& matchId, MatchStream::EventStreamFactory factory)
        -> Result<std::unique_ptr<MatchStream>>
    {
        return _match->openStream(matchId, std::move(factory));
    }

    auto Client::sendCommand(Command command, uint32_t sequenceNumber) -> Result<size_t> {
        if (!_session) {
            return std::unexpected(makeError(ErrorCode::Unauthorised,
                                             "There is no session - log in first."));
        }
        return _commands->sendCommand(_session->name, _session->otpSeed, command, sequenceNumber);
    }

    auto Client::sendCommandAs(const std::string& challengerName,
                               const std::string& otpSeedOrCode,
                               Command command,
                               uint32_t sequenceNumber) -> Result<size_t> {
        return _commands->sendCommand(challengerName, otpSeedOrCode, command, sequenceNumber);
    }

    auto Client::session() const -> const std::optional<AuthSession>& {
        return _session;
    }

} // namespace kf
