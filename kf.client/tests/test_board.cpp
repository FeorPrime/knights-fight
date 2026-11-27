// The text board: the fighters are on their squares, the bonuses are drawn,
// and a fighter standing on a bonus keeps its cell.

#include "game/BoardRenderer.h"
#include "models/MatchState.h"

#include <iostream>
#include <sstream>
#include <string>
#include <string_view>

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

    // The character of the square (x, y) in a rendered board. The grid rows are
    // the lines that carry a '|'; the header and the borders do not.
    char cellAt(const std::string& board, int x, int y) {
        std::istringstream lines(board);
        std::string line;
        int row = -1;
        while (std::getline(lines, line)) {
            const auto bar = line.find('|');
            if (bar == std::string::npos) {
                continue;
            }
            if (++row != y) {
                continue;
            }
            const auto offset = bar + 1 + x * 2;
            if (offset >= line.size()) {
                return '\0';
            }
            return line[offset];
        }
        return '\0';
    }

    models::FighterState fighter(const std::string& name, int x, int y, const std::string& direction) {
        models::FighterState f;
        f.id = name;
        f.name = name;
        f.position.x = x;
        f.position.y = y;
        f.direction = direction;
        f.hitPoints = 3;
        f.maxHitPoints = 3;
        f.isAlive = true;
        f.mainWeapon = "Sword";
        f.offhandItem = "Shield";
        return f;
    }

    models::MatchState state() {
        models::MatchState s;
        s.matchId = "match-1";
        s.status = "InProgress";
        s.winner = "None";
        s.turnNumber = 12;
        s.boundsMin.x = 0;
        s.boundsMin.y = 0;
        s.boundsMax.x = 19;
        s.boundsMax.y = 19;
        s.fighter1 = fighter("Alice", 1, 1, "East");
        s.fighter2 = fighter("Bob", 18, 18, "West");
        return s;
    }

}

int main() {
    const auto board = game::renderBoard(state());

    // The two fighters are on their squares. The assertion looks at the grid, not
    // at the whole board - the header spells the markers out, so a plain
    // find("X") would pass even with an empty grid.
    check(cellAt(board, 1, 1) == 'X', "the first fighter is drawn on its square");
    check(cellAt(board, 18, 18) == 'O', "the second fighter is drawn on its square");

    // The board is 20 rows of 20 cells plus the header and the footer.
    std::size_t rows = 0;
    for (char c : board) {
        if (c == '\n') ++rows;
    }
    check(rows == 25, "the board has 20 rows plus the header and the footer");

    check(board.find("Alice") != std::string::npos, "the header names the fighters");
    check(board.find("3/3") != std::string::npos, "the header shows the hit points");
    check(board.find("turn 12") != std::string::npos, "the footer shows the turn number");
    check(board.find("(0,0)-(19,19)") != std::string::npos, "the footer shows the bounds");

    // A cell outside the bounds is blank, a cell inside is a dot.
    auto shrunk = state();
    shrunk.boundsMin.x = 2;
    shrunk.boundsMin.y = 2;
    shrunk.boundsMax.x = 17;
    shrunk.boundsMax.y = 17;
    const auto shrunkBoard = game::renderBoard(shrunk);
    check(shrunkBoard.find("(2,2)-(17,17)") != std::string::npos, "the shrunk bounds are shown");
    check(cellAt(shrunkBoard, 0, 0) == ' ', "a square outside the bounds is blank");
    check(cellAt(shrunkBoard, 2, 2) == '.', "a square inside the bounds is a dot");

    // A bonus is drawn on its square, and a collected one is drawn dimmed.
    auto withBonus = state();
    withBonus.bonuses.push_back(models::BonusState{"bonus-1", "Heart", {5, 5}, 1, false, false});
    const auto bonusBoard = game::renderBoard(withBonus);
    check(cellAt(bonusBoard, 5, 5) == 'h', "a live bonus is drawn on its square");

    auto collectedBonus = withBonus;
    collectedBonus.bonuses[0].isCollected = true;
    const auto collectedBoard = game::renderBoard(collectedBonus);
    check(cellAt(collectedBoard, 5, 5) == '.', "a collected bonus is dimmed");
    check(collectedBoard.find('h') == std::string::npos, "a collected bonus is not drawn as a bonus");

    // A fighter standing on a bonus keeps its cell - the fighter wins.
    auto fighterOnBonus = withBonus;
    fighterOnBonus.fighter1.position.x = 5;
    fighterOnBonus.fighter1.position.y = 5;
    const auto fighterBoard = game::renderBoard(fighterOnBonus);
    check(cellAt(fighterBoard, 5, 5) == 'X', "the fighter keeps its cell");

    // A fighter that stands outside the shrunk bounds is still drawn: the engine
    // leaves it alive out there for a turn or two, taking damage.
    auto fighterOutside = shrunk;
    fighterOutside.fighter1.position.x = 0;
    fighterOutside.fighter1.position.y = 0;
    const auto outsideBoard = game::renderBoard(fighterOutside);
    check(cellAt(outsideBoard, 0, 0) == 'X', "a fighter outside the bounds is still drawn");

    // The arrow stands for the direction. An unknown direction claims nothing -
    // it must not be drawn as a direction the API never sent.
    check(std::string_view(game::directionArrow("North")) == "^", "north points up");
    check(std::string_view(game::directionArrow("East")) == ">", "east points right");
    check(std::string_view(game::directionArrow("Nowhere")) == "?", "an unknown direction claims nothing");

    if (failures == 0) {
        std::cout << "All board tests passed!\n";
        return 0;
    }
    std::cerr << failures << " board test(s) failed.\n";
    return 1;
}
