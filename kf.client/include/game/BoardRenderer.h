// The text board: the battlefield of a match drawn as a grid of characters.

#ifndef KF_CLIENT_BOARDRENDERER_H
#define KF_CLIENT_BOARDRENDERER_H

#include "models/MatchState.h"

#include <string>

namespace game {

    /// The size of the battlefield - it starts at 20x20 and shrinks from every side.
    inline constexpr int BOARD_SIZE = 20;

    /// Renders the battlefield as text. A pure function: the same state renders the
    /// same board.
    std::string renderBoard(const models::MatchState& state);

    /// The arrow that stands for a direction: North, South, East or West.
    const char* directionArrow(const std::string& direction);

} // namespace game

#endif //KF_CLIENT_BOARDRENDERER_H
