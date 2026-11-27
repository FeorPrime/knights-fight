// The vocabulary of the wire format.
//
// The names here are the names the API sends and the UDP protocol accepts.
// They are the contract with the server, so they live in exactly one place:
// the .NET bot compares against the same strings.

#ifndef KF_SDK_ENUMS_HPP
#define KF_SDK_ENUMS_HPP

#include <optional>
#include <string_view>

namespace kf {

    /// The cardinal directions of the board.
    enum class Direction { North, East, South, West };

    /// The main weapons a fighter can hold.
    enum class MainWeapon { Sword, Spear, Bow };

    /// The offhand items a fighter can hold.
    enum class OffhandItem { Shield, Hammer, GrapplingHook };

    /// The bonus entities on the battlefield.
    enum class BonusType { Heart, Horse, Reverse, Ring, Tp, Bolt, Storm };

    /// The five commands the game protocol accepts.
    enum class Command { Move, TurnLeft, TurnRight, HitMain, HitOff };

    [[nodiscard]] auto toString(Direction value) -> std::string_view;
    [[nodiscard]] auto toString(MainWeapon value) -> std::string_view;
    [[nodiscard]] auto toString(OffhandItem value) -> std::string_view;
    [[nodiscard]] auto toString(BonusType value) -> std::string_view;

    /// The text the UDP packet carries: "move", "turn left", "turn right",
    /// "hit_main", "hit_off" - the grammar of CommandParser.cs on the server.
    [[nodiscard]] auto toString(Command value) -> std::string_view;

    /// The parsers ignore the case and never throw. An unknown value is an
    /// empty optional, so a value the SDK does not know cannot break a bot.
    [[nodiscard]] auto parseDirection(std::string_view text) noexcept -> std::optional<Direction>;
    [[nodiscard]] auto parseMainWeapon(std::string_view text) noexcept -> std::optional<MainWeapon>;
    [[nodiscard]] auto parseOffhandItem(std::string_view text) noexcept -> std::optional<OffhandItem>;
    [[nodiscard]] auto parseBonusType(std::string_view text) noexcept -> std::optional<BonusType>;
    [[nodiscard]] auto parseCommand(std::string_view text) noexcept -> std::optional<Command>;

} // namespace kf

#endif // KF_SDK_ENUMS_HPP
