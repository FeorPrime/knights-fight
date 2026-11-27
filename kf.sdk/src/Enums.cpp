#include "kf/sdk/Enums.hpp"

#include <cctype>
#include <cstddef>

namespace kf {

    namespace {
        auto equalsIgnoreCase(std::string_view a, std::string_view b) noexcept -> bool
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

        /// Compares the text with one command word. The case does not matter and
        /// a run of spaces in the text matches the single space of the word, so
        /// "turn  left" is "turn left". The underscore of "hit_main" is part of
        /// the word: "hit main" is not the command, and neither is "hitmain".
        /// A space between two letters of the same word is a mismatch too.
        ///
        /// The comparison allocates nothing, so the parser cannot throw.
        auto equalsCommand(std::string_view text, std::string_view word) noexcept -> bool
        {
            std::size_t index = 0;
            const auto isSpace = [](char c) {
                return std::isspace(static_cast<unsigned char>(c)) != 0;
            };

            // Only the spaces at the start of a word may be skipped: a space
            // between two letters of the same word is a mismatch.
            bool atWordStart = true;

            for (const auto expected : word) {
                if (expected == ' ') {
                    if (index >= text.size() || !isSpace(text[index])) {
                        return false;
                    }
                    while (index < text.size() && isSpace(text[index])) {
                        ++index;
                    }
                    atWordStart = true;
                    continue;
                }

                if (atWordStart) {
                    while (index < text.size() && isSpace(text[index])) {
                        ++index;
                    }
                    atWordStart = false;
                }
                if (index >= text.size()) {
                    return false;
                }
                if (std::tolower(static_cast<unsigned char>(text[index])) !=
                    std::tolower(static_cast<unsigned char>(expected))) {
                    return false;
                }
                ++index;
            }

            while (index < text.size() && isSpace(text[index])) {
                ++index;
            }
            return index == text.size();
        }
    } // namespace

    auto toString(Direction value) -> std::string_view {
        switch (value) {
            case Direction::North: return "North";
            case Direction::East:  return "East";
            case Direction::South: return "South";
            case Direction::West:  return "West";
        }
        return {};
    }

    auto toString(MainWeapon value) -> std::string_view {
        switch (value) {
            case MainWeapon::Sword: return "Sword";
            case MainWeapon::Spear: return "Spear";
            case MainWeapon::Bow:   return "Bow";
        }
        return {};
    }

    auto toString(OffhandItem value) -> std::string_view {
        switch (value) {
            case OffhandItem::Shield:        return "Shield";
            case OffhandItem::Hammer:        return "Hammer";
            case OffhandItem::GrapplingHook: return "GrapplingHook";
        }
        return {};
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
        return {};
    }

    auto toString(Command value) -> std::string_view {
        switch (value) {
            case Command::Move:      return "move";
            case Command::TurnLeft:  return "turn left";
            case Command::TurnRight: return "turn right";
            case Command::HitMain:   return "hit_main";
            case Command::HitOff:    return "hit_off";
        }
        return {};
    }

    auto parseDirection(std::string_view text) noexcept -> std::optional<Direction> {
        if (equalsIgnoreCase(text, "North")) return Direction::North;
        if (equalsIgnoreCase(text, "East"))  return Direction::East;
        if (equalsIgnoreCase(text, "South")) return Direction::South;
        if (equalsIgnoreCase(text, "West"))  return Direction::West;
        return std::nullopt;
    }

    auto parseMainWeapon(std::string_view text) noexcept -> std::optional<MainWeapon> {
        if (equalsIgnoreCase(text, "Sword")) return MainWeapon::Sword;
        if (equalsIgnoreCase(text, "Spear")) return MainWeapon::Spear;
        if (equalsIgnoreCase(text, "Bow"))   return MainWeapon::Bow;
        return std::nullopt;
    }

    auto parseOffhandItem(std::string_view text) noexcept -> std::optional<OffhandItem> {
        if (equalsIgnoreCase(text, "Shield"))        return OffhandItem::Shield;
        if (equalsIgnoreCase(text, "Hammer"))        return OffhandItem::Hammer;
        if (equalsIgnoreCase(text, "GrapplingHook")) return OffhandItem::GrapplingHook;
        return std::nullopt;
    }

    auto parseBonusType(std::string_view text) noexcept -> std::optional<BonusType> {
        if (equalsIgnoreCase(text, "Heart"))   return BonusType::Heart;
        if (equalsIgnoreCase(text, "Horse"))   return BonusType::Horse;
        if (equalsIgnoreCase(text, "Reverse")) return BonusType::Reverse;
        if (equalsIgnoreCase(text, "Ring"))    return BonusType::Ring;
        if (equalsIgnoreCase(text, "Tp"))      return BonusType::Tp;
        if (equalsIgnoreCase(text, "Bolt"))    return BonusType::Bolt;
        if (equalsIgnoreCase(text, "Storm"))   return BonusType::Storm;
        return std::nullopt;
    }

    auto parseCommand(std::string_view text) noexcept -> std::optional<Command> {
        if (equalsCommand(text, "move"))       return Command::Move;
        if (equalsCommand(text, "turn left"))  return Command::TurnLeft;
        if (equalsCommand(text, "turn right")) return Command::TurnRight;
        if (equalsCommand(text, "hit_main"))   return Command::HitMain;
        if (equalsCommand(text, "hit_off"))    return Command::HitOff;
        return std::nullopt;
    }

} // namespace kf
