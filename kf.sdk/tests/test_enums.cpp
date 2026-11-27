// The vocabulary of the wire format: the directions, the weapons, the
// offhand items, the bonuses and the five game commands.
//
// The parsers are case-insensitive and never throw - a value the SDK does
// not know is an empty optional, so a new weapon on the server does not
// break a bot.

#include "kf/sdk/Enums.hpp"

#include <iostream>
#include <string>

namespace {

    int failures = 0;

    void check(bool condition, const std::string& what) {
        if (!condition) {
            std::cerr << "[FAIL] " << what << "\n";
            ++failures;
        } else {
            std::cout << "[ok] " << what << "\n";
        }
    }

} // namespace

void test_direction_names() {
    check(kf::toString(kf::Direction::North) == "North", "North");
    check(kf::toString(kf::Direction::East) == "East", "East");
    check(kf::toString(kf::Direction::South) == "South", "South");
    check(kf::toString(kf::Direction::West) == "West", "West");

    check(kf::parseDirection("North") == kf::Direction::North, "North parses");
    check(kf::parseDirection("south") == kf::Direction::South, "the parser ignores the case");
    check(!kf::parseDirection("Up").has_value(), "an unknown direction has no value");
}

void test_weapon_names() {
    check(kf::toString(kf::MainWeapon::Sword) == "Sword", "Sword");
    check(kf::toString(kf::MainWeapon::Spear) == "Spear", "Spear");
    check(kf::toString(kf::MainWeapon::Bow) == "Bow", "Bow");

    check(kf::parseMainWeapon("Bow") == kf::MainWeapon::Bow, "Bow parses");
    check(!kf::parseMainWeapon("Axe").has_value(), "an unknown weapon has no value");
}

void test_offhand_names() {
    check(kf::toString(kf::OffhandItem::Shield) == "Shield", "Shield");
    check(kf::toString(kf::OffhandItem::Hammer) == "Hammer", "Hammer");
    check(kf::toString(kf::OffhandItem::GrapplingHook) == "GrapplingHook", "GrapplingHook");

    check(kf::parseOffhandItem("GrapplingHook") == kf::OffhandItem::GrapplingHook, "GrapplingHook parses");
    check(kf::parseOffhandItem("grapplinghook") == kf::OffhandItem::GrapplingHook, "the parser ignores the case");
}

void test_bonus_names() {
    check(kf::toString(kf::BonusType::Heart) == "Heart", "Heart");
    check(kf::toString(kf::BonusType::Horse) == "Horse", "Horse");
    check(kf::toString(kf::BonusType::Reverse) == "Reverse", "Reverse");
    check(kf::toString(kf::BonusType::Ring) == "Ring", "Ring");
    check(kf::toString(kf::BonusType::Tp) == "Tp", "Tp");
    check(kf::toString(kf::BonusType::Bolt) == "Bolt", "Bolt");
    check(kf::toString(kf::BonusType::Storm) == "Storm", "Storm");

    check(kf::parseBonusType("Tp") == kf::BonusType::Tp, "Tp parses");
    check(!kf::parseBonusType("Dragon").has_value(), "an unknown bonus has no value");
}

void test_command_text() {
    check(kf::toString(kf::Command::Move) == "move", "move");
    check(kf::toString(kf::Command::TurnLeft) == "turn left", "turn left");
    check(kf::toString(kf::Command::TurnRight) == "turn right", "turn right");
    check(kf::toString(kf::Command::HitMain) == "hit_main", "hit_main");
    check(kf::toString(kf::Command::HitOff) == "hit_off", "hit_off");

    check(kf::parseCommand("move") == kf::Command::Move, "move parses");
    check(kf::parseCommand("TURN LEFT") == kf::Command::TurnLeft, "the parser ignores the case");
    check(kf::parseCommand("turn  left") == kf::Command::TurnLeft, "the parser folds the spaces");
    check(!kf::parseCommand("jump").has_value(), "an unknown command has no value");
}

int main() {
    test_direction_names();
    test_weapon_names();
    test_offhand_names();
    test_bonus_names();
    test_command_text();

    if (failures > 0) {
        std::cerr << failures << " check(s) failed.\n";
        return 1;
    }
    std::cout << "All checks passed.\n";
    return 0;
}
