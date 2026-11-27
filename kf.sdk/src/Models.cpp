#include "kf/sdk/Models.hpp"

#include <format>
#include <new>
#include <optional>

namespace kf {

    namespace {

        // What a payload is supposed to be, named in the messages: "The match
        // state has no 'fighter1'."
        constexpr std::string_view POSITION = "position";
        constexpr std::string_view FIGHTER = "fighter";
        constexpr std::string_view BONUS = "bonus";
        constexpr std::string_view EVENT = "event";
        constexpr std::string_view STATE = "match state";
        constexpr std::string_view FRAME = "event frame";

        /// The error a payload that does not carry a required field gets.
        [[nodiscard]] auto missing(std::string_view what, std::string_view field) -> Error {
            return makeError(ErrorCode::Protocol, std::format("The {} has no '{}'.", what, field));
        }

        /// The error a payload that carries a field of the wrong type gets.
        [[nodiscard]] auto wrongType(std::string_view what, std::string_view field) -> Error {
            return makeError(ErrorCode::Protocol,
                             std::format("The {} has a '{}' of the wrong type.", what, field));
        }

        /// Reads a required string field.
        [[nodiscard]] auto readString(const nlohmann::json& json, std::string_view what,
                                      std::string_view field) -> Result<std::string>
        {
            const auto it = json.find(field);
            if (it == json.end()) return std::unexpected(missing(what, field));
            if (!it->is_string()) return std::unexpected(wrongType(what, field));
            return it->get<std::string>();
        }

        /// Reads a required integer field.
        [[nodiscard]] auto readInt(const nlohmann::json& json, std::string_view what,
                                   std::string_view field) -> Result<int>
        {
            const auto it = json.find(field);
            if (it == json.end()) return std::unexpected(missing(what, field));
            if (!it->is_number_integer()) return std::unexpected(wrongType(what, field));
            return it->get<int>();
        }

        /// Reads a required boolean field.
        [[nodiscard]] auto readBool(const nlohmann::json& json, std::string_view what,
                                    std::string_view field) -> Result<bool>
        {
            const auto it = json.find(field);
            if (it == json.end()) return std::unexpected(missing(what, field));
            if (!it->is_boolean()) return std::unexpected(wrongType(what, field));
            return it->get<bool>();
        }

        /// Reads a required object field. The pointer stays valid as long as
        /// the payload it was read from does.
        [[nodiscard]] auto readObject(const nlohmann::json& json, std::string_view what,
                                      std::string_view field) -> Result<const nlohmann::json*>
        {
            const auto it = json.find(field);
            if (it == json.end()) return std::unexpected(missing(what, field));
            if (!it->is_object()) return std::unexpected(wrongType(what, field));
            return &(*it);
        }

        /// Reads a required array field. The pointer stays valid as long as the
        /// payload it was read from does.
        [[nodiscard]] auto readArray(const nlohmann::json& json, std::string_view what,
                                     std::string_view field) -> Result<const nlohmann::json*>
        {
            const auto it = json.find(field);
            if (it == json.end()) return std::unexpected(missing(what, field));
            if (!it->is_array()) return std::unexpected(wrongType(what, field));
            return &(*it);
        }

        /// Reads a required array of strings.
        [[nodiscard]] auto readStringArray(const nlohmann::json& json, std::string_view what,
                                           std::string_view field)
            -> Result<std::vector<std::string>>
        {
            const auto array = readArray(json, what, field);
            if (!array) return std::unexpected(array.error());

            std::vector<std::string> values;
            for (const auto& item : **array) {
                if (!item.is_string()) return std::unexpected(wrongType(what, field));
                values.push_back(item.get<std::string>());
            }
            return values;
        }

        /// Reads a field into the target and reports what went wrong. The
        /// reader is one of the read* helpers above.
        template <class T>
        [[nodiscard]] auto readInto(const nlohmann::json& json, std::string_view what,
                                    std::string_view field, T& target,
                                    Result<T> (*reader)(const nlohmann::json&, std::string_view,
                                                        std::string_view)) -> std::optional<Error>
        {
            auto value = reader(json, what, field);
            if (!value) return value.error();
            target = std::move(*value);
            return std::nullopt;
        }

        /// Reads an object field and parses it with the given parser.
        template <class T>
        [[nodiscard]] auto readNested(const nlohmann::json& json, std::string_view what,
                                      std::string_view field, T& target,
                                      Result<T> (*parser)(const nlohmann::json&))
            -> std::optional<Error>
        {
            const auto object = readObject(json, what, field);
            if (!object) return object.error();

            auto parsed = parser(**object);
            if (!parsed) return parsed.error();

            target = std::move(*parsed);
            return std::nullopt;
        }

    } // namespace

    namespace detail {

        auto parsePosition(const nlohmann::json& json) -> Result<Position> {
            try {
                Position position;
                if (const auto error = readInto(json, POSITION, "x", position.x, readInt)) {
                    return std::unexpected(*error);
                }
                if (const auto error = readInto(json, POSITION, "y", position.y, readInt)) {
                    return std::unexpected(*error);
                }
                return position;
            } catch (const std::bad_alloc&) {
                return std::unexpected(makeError(ErrorCode::OutOfMemory, "The SDK ran out of memory."));
            } catch (...) {
                return std::unexpected(makeError(ErrorCode::Protocol, "The payload could not be parsed."));
            }
        }

        auto parseFighterState(const nlohmann::json& json) -> Result<FighterState> {
            try {
                FighterState fighter;
                if (const auto error = readInto(json, FIGHTER, "id", fighter.id, readString)) {
                    return std::unexpected(*error);
                }
                if (const auto error = readInto(json, FIGHTER, "name", fighter.name, readString)) {
                    return std::unexpected(*error);
                }
                if (const auto error = readNested(json, FIGHTER, "position", fighter.position,
                                                  &parsePosition)) {
                    return std::unexpected(*error);
                }
                if (const auto error = readInto(json, FIGHTER, "direction", fighter.direction,
                                                 readString)) {
                    return std::unexpected(*error);
                }
                if (const auto error = readInto(json, FIGHTER, "hitPoints", fighter.hitPoints,
                                                 readInt)) {
                    return std::unexpected(*error);
                }
                if (const auto error = readInto(json, FIGHTER, "maxHitPoints", fighter.maxHitPoints,
                                                 readInt)) {
                    return std::unexpected(*error);
                }
                if (const auto error = readInto(json, FIGHTER, "isAlive", fighter.isAlive,
                                                 readBool)) {
                    return std::unexpected(*error);
                }
                if (const auto error = readInto(json, FIGHTER, "isShieldActive",
                                                 fighter.isShieldActive, readBool)) {
                    return std::unexpected(*error);
                }
                if (const auto error = readInto(json, FIGHTER, "mainWeapon", fighter.mainWeapon,
                                                 readString)) {
                    return std::unexpected(*error);
                }
                if (const auto error = readInto(json, FIGHTER, "offhandItem", fighter.offhandItem,
                                                 readString)) {
                    return std::unexpected(*error);
                }
                if (const auto error = readInto(json, FIGHTER, "activeBonuses",
                                                 fighter.activeBonuses, readStringArray)) {
                    return std::unexpected(*error);
                }
                if (const auto error = readInto(json, FIGHTER, "bufferedMovesCount",
                                                 fighter.bufferedMovesCount, readInt)) {
                    return std::unexpected(*error);
                }
                return fighter;
            } catch (const std::bad_alloc&) {
                return std::unexpected(makeError(ErrorCode::OutOfMemory, "The SDK ran out of memory."));
            } catch (...) {
                return std::unexpected(makeError(ErrorCode::Protocol, "The payload could not be parsed."));
            }
        }

        auto parseBonusState(const nlohmann::json& json) -> Result<BonusState> {
            try {
                BonusState bonus;
                if (const auto error = readInto(json, BONUS, "id", bonus.id, readString)) {
                    return std::unexpected(*error);
                }
                if (const auto error = readInto(json, BONUS, "type", bonus.type, readString)) {
                    return std::unexpected(*error);
                }
                if (const auto error = readNested(json, BONUS, "position", bonus.position,
                                                  &parsePosition)) {
                    return std::unexpected(*error);
                }
                if (const auto error = readInto(json, BONUS, "hitPoints", bonus.hitPoints,
                                                 readInt)) {
                    return std::unexpected(*error);
                }
                if (const auto error = readInto(json, BONUS, "isCollected", bonus.isCollected,
                                                 readBool)) {
                    return std::unexpected(*error);
                }
                if (const auto error = readInto(json, BONUS, "isDestroyed", bonus.isDestroyed,
                                                 readBool)) {
                    return std::unexpected(*error);
                }
                return bonus;
            } catch (const std::bad_alloc&) {
                return std::unexpected(makeError(ErrorCode::OutOfMemory, "The SDK ran out of memory."));
            } catch (...) {
                return std::unexpected(makeError(ErrorCode::Protocol, "The payload could not be parsed."));
            }
        }

        auto parseMatchEvent(const nlohmann::json& json) -> Result<MatchEvent> {
            try {
                MatchEvent event;
                if (const auto error = readInto(json, EVENT, "eventType", event.eventType,
                                                 readString)) {
                    return std::unexpected(*error);
                }
                if (const auto error = readInto(json, EVENT, "description", event.description,
                                                 readString)) {
                    return std::unexpected(*error);
                }

                // The API sends null for the fields an event does not carry.
                if (const auto it = json.find("subjectId");
                    it != json.end() && !it->is_null()) {
                    if (!it->is_string()) return std::unexpected(wrongType(EVENT, "subjectId"));
                    event.subjectId = it->get<std::string>();
                }
                if (const auto it = json.find("position");
                    it != json.end() && !it->is_null()) {
                    if (!it->is_object()) return std::unexpected(wrongType(EVENT, "position"));
                    auto position = parsePosition(*it);
                    if (!position) return std::unexpected(position.error());
                    event.position = *position;
                    event.hasPosition = true;
                }
                if (const auto it = json.find("value"); it != json.end() && !it->is_null()) {
                    if (!it->is_number_integer()) return std::unexpected(wrongType(EVENT, "value"));
                    event.value = it->get<int>();
                    event.hasValue = true;
                }
                return event;
            } catch (const std::bad_alloc&) {
                return std::unexpected(makeError(ErrorCode::OutOfMemory, "The SDK ran out of memory."));
            } catch (...) {
                return std::unexpected(makeError(ErrorCode::Protocol, "The payload could not be parsed."));
            }
        }

    } // namespace detail

    auto parseMatchState(const nlohmann::json& json) -> Result<MatchState> {
        try {
            MatchState state;
            if (const auto error = readInto(json, STATE, "matchId", state.matchId, readString)) {
                return std::unexpected(*error);
            }
            if (const auto error = readInto(json, STATE, "status", state.status, readString)) {
                return std::unexpected(*error);
            }
            if (const auto error = readInto(json, STATE, "winner", state.winner, readString)) {
                return std::unexpected(*error);
            }
            if (const auto error = readInto(json, STATE, "turnNumber", state.turnNumber, readInt)) {
                return std::unexpected(*error);
            }
            if (const auto error = readNested(json, STATE, "boundsMin", state.boundsMin,
                                              &detail::parsePosition)) {
                return std::unexpected(*error);
            }
            if (const auto error = readNested(json, STATE, "boundsMax", state.boundsMax,
                                              &detail::parsePosition)) {
                return std::unexpected(*error);
            }
            if (const auto error = readNested(json, STATE, "fighter1", state.fighter1,
                                              &detail::parseFighterState)) {
                return std::unexpected(*error);
            }
            if (const auto error = readNested(json, STATE, "fighter2", state.fighter2,
                                              &detail::parseFighterState)) {
                return std::unexpected(*error);
            }

            const auto bonuses = readArray(json, STATE, "bonuses");
            if (!bonuses) return std::unexpected(bonuses.error());
            for (const auto& bonus : **bonuses) {
                if (!bonus.is_object()) return std::unexpected(wrongType(STATE, "bonuses"));
                auto parsed = detail::parseBonusState(bonus);
                if (!parsed) return std::unexpected(parsed.error());
                state.bonuses.push_back(std::move(*parsed));
            }
            return state;
        } catch (const std::bad_alloc&) {
            return std::unexpected(makeError(ErrorCode::OutOfMemory, "The SDK ran out of memory."));
        } catch (...) {
            return std::unexpected(makeError(ErrorCode::Protocol, "The payload could not be parsed."));
        }
    }

    auto parseMatchEventFrame(const nlohmann::json& json) -> Result<MatchEventFrame> {
        try {
            MatchEventFrame frame;
            if (const auto error = readInto(json, FRAME, "matchId", frame.matchId, readString)) {
                return std::unexpected(*error);
            }
            if (const auto error = readInto(json, FRAME, "kind", frame.kind, readString)) {
                return std::unexpected(*error);
            }
            if (const auto error = readInto(json, FRAME, "turnNumber", frame.turnNumber, readInt)) {
                return std::unexpected(*error);
            }

            const auto events = readArray(json, FRAME, "events");
            if (!events) return std::unexpected(events.error());
            for (const auto& event : **events) {
                if (!event.is_object()) return std::unexpected(wrongType(FRAME, "events"));
                auto parsed = detail::parseMatchEvent(event);
                if (!parsed) return std::unexpected(parsed.error());
                frame.events.push_back(std::move(*parsed));
            }

            if (const auto error = readNested(json, FRAME, "state", frame.state,
                                              &parseMatchState)) {
                return std::unexpected(*error);
            }
            return frame;
        } catch (const std::bad_alloc&) {
            return std::unexpected(makeError(ErrorCode::OutOfMemory, "The SDK ran out of memory."));
        } catch (...) {
            return std::unexpected(makeError(ErrorCode::Protocol, "The payload could not be parsed."));
        }
    }

    auto parseMatchStateText(std::string_view text) -> Result<MatchState> {
        try {
            // The parse that does not throw: a body that is not JSON comes back
            // discarded, and the message names no part of it.
            const auto json = nlohmann::json::parse(text, nullptr, false);
            if (json.is_discarded()) {
                return std::unexpected(
                    makeError(ErrorCode::Protocol, "The match state is not valid JSON."));
            }
            return parseMatchState(json);
        } catch (const std::bad_alloc&) {
            return std::unexpected(makeError(ErrorCode::OutOfMemory, "The SDK ran out of memory."));
        } catch (...) {
            return std::unexpected(makeError(ErrorCode::Protocol, "The payload could not be parsed."));
        }
    }

    auto parseMatchEventFrameText(std::string_view text) -> Result<MatchEventFrame> {
        try {
            const auto json = nlohmann::json::parse(text, nullptr, false);
            if (json.is_discarded()) {
                return std::unexpected(
                    makeError(ErrorCode::Protocol, "The event frame is not valid JSON."));
            }
            return parseMatchEventFrame(json);
        } catch (const std::bad_alloc&) {
            return std::unexpected(makeError(ErrorCode::OutOfMemory, "The SDK ran out of memory."));
        } catch (...) {
            return std::unexpected(makeError(ErrorCode::Protocol, "The payload could not be parsed."));
        }
    }

} // namespace kf
