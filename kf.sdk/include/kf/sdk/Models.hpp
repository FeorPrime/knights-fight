// The mirror of the match state the API streams. The names follow the camelCase
// the API produces, so a payload can be read without a translation layer.
//
// The way in is parseMatchState and parseMatchEventFrame - and their Text
// siblings, which take the body as text. They check the shape of the payload
// and answer with a protocol error when it does not fit, and they never throw.
// nlohmann's get<T>() is the convenience path for the best-effort case: it
// fills the target when the payload fits and leaves it at its defaults when
// it does not.

#ifndef KF_SDK_MODELS_HPP
#define KF_SDK_MODELS_HPP

#include "kf/sdk/Error.hpp"

#include <nlohmann/json.hpp>
#include <string>
#include <string_view>
#include <vector>

namespace kf {

    /// A square of the battlefield.
    struct Position {
        int x{};
        int y{};
    };

    /// The state of one fighter.
    struct FighterState {
        std::string id;
        std::string name;
        Position position;
        std::string direction;
        int hitPoints{};
        int maxHitPoints{};
        bool isAlive{};
        bool isShieldActive{};
        std::string mainWeapon;
        std::string offhandItem;
        std::vector<std::string> activeBonuses;
        int bufferedMovesCount{};
    };

    /// The state of one bonus entity on the battlefield.
    struct BonusState {
        std::string id;
        std::string type;
        Position position;
        int hitPoints{};
        bool isCollected{};
        bool isDestroyed{};
    };

    /// The whole state of a match at one point in time.
    struct MatchState {
        std::string matchId;
        std::string status;
        std::string winner;
        int turnNumber{};
        Position boundsMin;
        Position boundsMax;
        FighterState fighter1;
        FighterState fighter2;
        std::vector<BonusState> bonuses;
    };

    /// One thing that happened during a turn. The API sends null for the
    /// fields an event does not carry, so the optional ones are flagged.
    struct MatchEvent {
        std::string eventType;
        std::string description;
        std::string subjectId;
        bool hasPosition{};
        Position position;
        bool hasValue{};
        int value{};
    };

    /// One frame of the match stream: either the current state ("state") or a
    /// resolved turn ("turn").
    struct MatchEventFrame {
        std::string matchId;
        std::string kind;
        int turnNumber{};
        std::vector<MatchEvent> events;
        MatchState state;
    };

    namespace detail {

        /// The parsers the public entry points share. Each one checks the
        /// shape of the payload and answers with a protocol error when it does
        /// not fit.
        [[nodiscard]] auto parsePosition(const nlohmann::json& json) -> Result<Position>;
        [[nodiscard]] auto parseFighterState(const nlohmann::json& json) -> Result<FighterState>;
        [[nodiscard]] auto parseBonusState(const nlohmann::json& json) -> Result<BonusState>;
        [[nodiscard]] auto parseMatchEvent(const nlohmann::json& json) -> Result<MatchEvent>;

        /// Runs a parser and writes its answer into the target. nlohmann's
        /// get<T>() has no error channel, so the target keeps its defaults
        /// when the payload does not fit - and when the copy itself fails.
        template <class T>
        void assignIfParsed(const nlohmann::json& json, T& target,
                            Result<T> (*parser)(const nlohmann::json&))
        {
            try {
                if (const auto parsed = parser(json)) {
                    target = *parsed;
                }
            } catch (...) {
                // best effort: the target keeps its defaults
            }
        }

    } // namespace detail

    /// Reads a match state out of the API's JSON. The parsing never throws:
    /// a payload that does not match the expected shape is a protocol error.
    [[nodiscard]] auto parseMatchState(const nlohmann::json& json) -> Result<MatchState>;

    /// Reads one event frame out of the API's JSON.
    [[nodiscard]] auto parseMatchEventFrame(const nlohmann::json& json) -> Result<MatchEventFrame>;

    /// Reads a match state out of a body of JSON. A body that is not JSON at
    /// all is a protocol error, like a body that is JSON of the wrong shape.
    [[nodiscard]] auto parseMatchStateText(std::string_view text) -> Result<MatchState>;

    /// Reads one event frame out of a body of JSON.
    [[nodiscard]] auto parseMatchEventFrameText(std::string_view text) -> Result<MatchEventFrame>;

    // The from_json functions below are what nlohmann's get<T>() needs. They
    // have no error channel, so they are best-effort: a payload that does not
    // match the shape leaves the target at its defaults. The checked path is
    // parseMatchState / parseMatchEventFrame and their Text siblings.
    inline void from_json(const nlohmann::json& j, Position& p) {
        detail::assignIfParsed(j, p, &detail::parsePosition);
    }

    inline void from_json(const nlohmann::json& j, FighterState& f) {
        detail::assignIfParsed(j, f, &detail::parseFighterState);
    }

    inline void from_json(const nlohmann::json& j, BonusState& b) {
        detail::assignIfParsed(j, b, &detail::parseBonusState);
    }

    inline void from_json(const nlohmann::json& j, MatchState& s) {
        detail::assignIfParsed(j, s, &parseMatchState);
    }

    inline void from_json(const nlohmann::json& j, MatchEvent& e) {
        detail::assignIfParsed(j, e, &detail::parseMatchEvent);
    }

    inline void from_json(const nlohmann::json& j, MatchEventFrame& f) {
        detail::assignIfParsed(j, f, &parseMatchEventFrame);
    }

    /// What the lobby's long poll answers. The server sends the message of its
    /// own, so a caller can show it as it is.
    struct LobbyJoin {
        bool success{};
        std::string message;
        std::string matchId;    // empty when no match started
        std::string opponent;   // empty when no match started
    };

    /// One challenger the lobby reports.
    struct LobbyPlayer {
        std::string name;
        bool isReady{};
        std::string status;
        std::string lastActive;   // an ISO-8601 timestamp
        std::string readySince;   // an ISO-8601 timestamp, empty when never
        std::string avatarUrl;
        std::string matchId;      // empty when the player is not fighting
        std::string opponent;     // empty when the player is not fighting
    };

    /// What `GET /api/lobby/status` reports.
    struct LobbyStatus {
        int waitingCount{};
        std::vector<std::string> queue;
        std::vector<LobbyPlayer> players;
    };

    /// What a fight needs: the bearer token for the protected endpoints, the
    /// OTP seed the game commands are signed with, and the name of the
    /// challenger the session belongs to.
    struct AuthSession {
        std::string name;
        std::string jwt;
        std::string otpSeed;
        std::string udpHost;
    };

} // namespace kf

#endif // KF_SDK_MODELS_HPP
