#include "kf/sdk/Models.hpp"

#include <format>

namespace kf {

    auto parseMatchState(const nlohmann::json& json) -> Result<MatchState> {
        try {
            MatchState state;
            json.get_to(state);
            return state;
        } catch (const std::exception& e) {
            return std::unexpected(makeError(ErrorCode::Protocol,
                                             std::format("The match state is not valid JSON: {}",
                                                         e.what())));
        }
    }

    auto parseMatchEventFrame(const nlohmann::json& json) -> Result<MatchEventFrame> {
        try {
            MatchEventFrame frame;
            json.get_to(frame);
            return frame;
        } catch (const std::exception& e) {
            return std::unexpected(makeError(ErrorCode::Protocol,
                                             std::format("The event frame is not valid JSON: {}",
                                                         e.what())));
        }
    }

} // namespace kf
