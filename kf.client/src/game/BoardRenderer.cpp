#include "game/BoardRenderer.h"

#include <format>

namespace game {

    namespace {

        /// Whether the square belongs to the current battlefield.
        bool inside(const models::MatchState& state, int x, int y) {
            return x >= state.boundsMin.x && x <= state.boundsMax.x
                && y >= state.boundsMin.y && y <= state.boundsMax.y;
        }

        /// The letter a bonus is drawn with. A collected or destroyed bonus is
        /// dimmed to a dot - it is still on the field, but it no longer matters.
        char bonusGlyph(const models::BonusState& bonus) {
            if (bonus.isCollected || bonus.isDestroyed) return '.';
            const auto& type = bonus.type;
            if (type == "Heart") return 'h';
            if (type == "Horse") return 'o';
            if (type == "Ring") return 'r';
            if (type == "Reverse") return 'v';
            if (type == "Tp") return 't';
            if (type == "Bolt") return 'b';
            if (type == "Storm") return 's';
            return '*';
        }

        /// The border above and below the grid. The corners line up with the
        /// '|' of the rows.
        std::string border() {
            return std::format("    +{}+\n", std::string(BOARD_SIZE * 2, '-'));
        }

    } // namespace

    const char* directionArrow(const std::string& direction) {
        if (direction == "North") return "^";
        if (direction == "South") return "v";
        if (direction == "West") return "<";
        if (direction == "East") return ">";
        // An unknown direction claims nothing - the web UI answers '•' here.
        return "?";
    }

    std::string renderBoard(const models::MatchState& state) {
        std::string out;

        out += std::format("  X  {:<16} HP {}/{}  {:<6} {} {}\n",
            state.fighter1.name, state.fighter1.hitPoints, state.fighter1.maxHitPoints,
            state.fighter1.mainWeapon, state.fighter1.direction,
            directionArrow(state.fighter1.direction));
        out += std::format("  O  {:<16} HP {}/{}  {:<6} {} {}\n",
            state.fighter2.name, state.fighter2.hitPoints, state.fighter2.maxHitPoints,
            state.fighter2.mainWeapon, state.fighter2.direction,
            directionArrow(state.fighter2.direction));

        out += border();

        for (int y = 0; y < BOARD_SIZE; ++y) {
            out += std::format("{:>3} |", y);
            for (int x = 0; x < BOARD_SIZE; ++x) {
                // The bounds only decide whether an empty square reads as '.' or
                // as blank space. A fighter or a bonus is drawn wherever it stands:
                // the engine leaves a fighter outside the field for a turn or two,
                // still alive and taking damage, and a fighter that vanishes is
                // worse than a hidden bonus.
                char cell = inside(state, x, y) ? '.' : ' ';
                bool fighterHere = false;
                if (state.fighter1.position.x == x && state.fighter1.position.y == y) {
                    cell = 'X';
                    fighterHere = true;
                }
                if (state.fighter2.position.x == x && state.fighter2.position.y == y) {
                    cell = 'O';
                    fighterHere = true;
                }
                // One character can only show one thing, so the fighter keeps the
                // cell and the bonus underneath it is not drawn at all.
                for (const auto& bonus : state.bonuses) {
                    if (bonus.position.x == x && bonus.position.y == y && !fighterHere) {
                        cell = bonusGlyph(bonus);
                    }
                }
                out += std::format("{} ", cell);
            }
            out += "|\n";
        }

        out += border();
        out += std::format("  turn {}  bounds ({},{})-({},{})  {}\n",
            state.turnNumber,
            state.boundsMin.x, state.boundsMin.y,
            state.boundsMax.x, state.boundsMax.y,
            state.status);

        return out;
    }

} // namespace game
