// The mirror of the match state the API streams. The names follow the camelCase the
// API produces, so a frame can be parsed with nlohmann's get<>() without a
// translation layer.

#ifndef KF_SDK_MODELS_HPP
#define KF_SDK_MODELS_HPP

#include "kf/sdk/Error.hpp"

#include <nlohmann/json.hpp>
#include <string>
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

    // The from_json functions below are what nlohmann's get<T>() needs. They
    // are the implementation of the parsing, not the API: a caller reaches
    // for parseMatchState and parseMatchEventFrame, which do not throw.
    inline void from_json(const nlohmann::json& j, Position& p) {
        j.at("x").get_to(p.x);
        j.at("y").get_to(p.y);
    }

    inline void from_json(const nlohmann::json& j, FighterState& f) {
        j.at("id").get_to(f.id);
        j.at("name").get_to(f.name);
        j.at("position").get_to(f.position);
        j.at("direction").get_to(f.direction);
        j.at("hitPoints").get_to(f.hitPoints);
        j.at("maxHitPoints").get_to(f.maxHitPoints);
        j.at("isAlive").get_to(f.isAlive);
        j.at("isShieldActive").get_to(f.isShieldActive);
        j.at("mainWeapon").get_to(f.mainWeapon);
        j.at("offhandItem").get_to(f.offhandItem);
        j.at("activeBonuses").get_to(f.activeBonuses);
        j.at("bufferedMovesCount").get_to(f.bufferedMovesCount);
    }

    inline void from_json(const nlohmann::json& j, BonusState& b) {
        j.at("id").get_to(b.id);
        j.at("type").get_to(b.type);
        j.at("position").get_to(b.position);
        j.at("hitPoints").get_to(b.hitPoints);
        j.at("isCollected").get_to(b.isCollected);
        j.at("isDestroyed").get_to(b.isDestroyed);
    }

    inline void from_json(const nlohmann::json& j, MatchState& s) {
        j.at("matchId").get_to(s.matchId);
        j.at("status").get_to(s.status);
        j.at("winner").get_to(s.winner);
        j.at("turnNumber").get_to(s.turnNumber);
        j.at("boundsMin").get_to(s.boundsMin);
        j.at("boundsMax").get_to(s.boundsMax);
        j.at("fighter1").get_to(s.fighter1);
        j.at("fighter2").get_to(s.fighter2);
        j.at("bonuses").get_to(s.bonuses);
    }

    inline void from_json(const nlohmann::json& j, MatchEvent& e) {
        j.at("eventType").get_to(e.eventType);
        j.at("description").get_to(e.description);
        // The API sends null for the fields an event does not carry.
        if (j.contains("subjectId") && j.at("subjectId").is_string()) {
            j.at("subjectId").get_to(e.subjectId);
        }
        if (j.contains("position") && j.at("position").is_object()) {
            j.at("position").get_to(e.position);
            e.hasPosition = true;
        }
        if (j.contains("value") && j.at("value").is_number()) {
            j.at("value").get_to(e.value);
            e.hasValue = true;
        }
    }

    inline void from_json(const nlohmann::json& j, MatchEventFrame& f) {
        j.at("matchId").get_to(f.matchId);
        j.at("kind").get_to(f.kind);
        j.at("turnNumber").get_to(f.turnNumber);
        j.at("events").get_to(f.events);
        j.at("state").get_to(f.state);
    }

    /// Reads a match state out of the API's JSON. The parsing never throws:
    /// a payload that does not match the expected shape is a protocol error.
    [[nodiscard]] auto parseMatchState(const nlohmann::json& json) -> Result<MatchState>;

    /// Reads one event frame out of the API's JSON.
    [[nodiscard]] auto parseMatchEventFrame(const nlohmann::json& json) -> Result<MatchEventFrame>;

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
    };

} // namespace kf

#endif // KF_SDK_MODELS_HPP
