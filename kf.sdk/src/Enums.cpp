#include "kf/sdk/Enums.hpp"

#include <algorithm>
#include <cctype>
#include <string>

namespace kf {

    namespace {
        auto equalsIgnoreCase(std::string_view a, std::string_view b) -> bool
        {
            if (a.size() != b.size()) {
                return false;
            }
            for (std::size_t i = 0; i < a.size(); ++i) {
                const auto left = static_cast<unsigned char>(a[i]);
                const auto right = static_cast<unsigned char>(b[i]);
                if (std::tolower(left) != std::tolower(right)) {
                    return false;
                }
            }
            return true;
        }

        /// The commands are matched loosely: the case does not matter and the
        /// spaces around the words do not either, the way the client has always
        /// accepted them.
        auto normalizeCommand(std::string_view text) -> std::string
        {
            std::string normalized;
            normalized.reserve(text.size());
            for (const auto c : text) {
                if (std::isspace(static_cast<unsigned char>(c))) {
                    continue;
                }
                normalized.push_back(static_cast<char>(std::tolower(static_cast<unsigned char>(c))));
            }
            return normalized;
        }
    } // namespace

    auto toString(Direction value) -> std::string_view {
        switch (value) {
            case Direction::North: return "North";
            case Direction::East:  return "East";
            case Direction::South: return "South";
            case Direction::West:  return "West";
        }
        return "North";
    }

    auto toString(MainWeapon value) -> std::string_view {
        switch (value) {
            case MainWeapon::Sword: return "Sword";
            case MainWeapon::Spear: return "Spear";
            case MainWeapon::Bow:   return "Bow";
        }
        return "Sword";
    }

    auto toString(OffhandItem value) -> std::string_view {
        switch (value) {
            case OffhandItem::Shield:        return "Shield";
            case OffhandItem::Hammer:        return "Hammer";
            case OffhandItem::GrapplingHook: return "GrapplingHook";
        }
        return "Shield";
    }

    auto toString(BonusType value) -> std::string_view {
        switch (value) {
            case BonusType::Heart:   return "Heart";
            case BonusType::Horse:   return "Horse";
            case BonusType::Reverse: return "Reverse";
            case BonusType::Ring:    return "Ring";
            case BonusType::Tp:      return "Tp";
            case BonusType::Bolt:    return "Bolt";
            case BonusType::Storm:   return "Storm";
        }
        return "Heart";
    }

    auto toString(Command value) -> std::string_view {
        switch (value) {
            case Command::Move:      return "move";
            case Command::TurnLeft:  return "turn left";
            case Command::TurnRight: return "turn right";
            case Command::HitMain:   return "hit_main";
            case Command::HitOff:    return "hit_off";
        }
        return "move";
    }

    auto parseDirection(std::string_view text) -> std::optional<Direction> {
        if (equalsIgnoreCase(text, "North")) return Direction::North;
        if (equalsIgnoreCase(text, "East"))  return Direction::East;
        if (equalsIgnoreCase(text, "South")) return Direction::South;
        if (equalsIgnoreCase(text, "West"))  return Direction::West;
        return std::nullopt;
    }

    auto parseMainWeapon(std::string_view text) -> std::optional<MainWeapon> {
        if (equalsIgnoreCase(text, "Sword")) return MainWeapon::Sword;
        if (equalsIgnoreCase(text, "Spear")) return MainWeapon::Spear;
        if (equalsIgnoreCase(text, "Bow"))   return MainWeapon::Bow;
        return std::nullopt;
    }

    auto parseOffhandItem(std::string_view text) -> std::optional<OffhandItem> {
        if (equalsIgnoreCase(text, "Shield"))        return OffhandItem::Shield;
        if (equalsIgnoreCase(text, "Hammer"))        return OffhandItem::Hammer;
        if (equalsIgnoreCase(text, "GrapplingHook")) return OffhandItem::GrapplingHook;
        return std::nullopt;
    }

    auto parseBonusType(std::string_view text) -> std::optional<BonusType> {
        if (equalsIgnoreCase(text, "Heart"))   return BonusType::Heart;
        if (equalsIgnoreCase(text, "Horse"))   return BonusType::Horse;
        if (equalsIgnoreCase(text, "Reverse")) return BonusType::Reverse;
        if (equalsIgnoreCase(text, "Ring"))    return BonusType::Ring;
        if (equalsIgnoreCase(text, "Tp"))      return BonusType::Tp;
        if (equalsIgnoreCase(text, "Bolt"))    return BonusType::Bolt;
        if (equalsIgnoreCase(text, "Storm"))   return BonusType::Storm;
        return std::nullopt;
    }

    auto parseCommand(std::string_view text) -> std::optional<Command> {
        const auto normalized = normalizeCommand(text);
        if (normalized == "move")      return Command::Move;
        if (normalized == "turnleft")  return Command::TurnLeft;
        if (normalized == "turnright") return Command::TurnRight;
        if (normalized == "hitmain")   return Command::HitMain;
        if (normalized == "hitoff")    return Command::HitOff;
        return std::nullopt;
    }

} // namespace kf
