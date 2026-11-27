#include "kf/sdk/http/SseOutcome.hpp"

#include <format>

namespace kf::http {

    auto describeStreamOutcome(const SseOutcome& outcome) -> std::string {
        if (!outcome) {
            // The transport failed: the connection was refused, or the stream was
            // reset in the middle. The status libcurl keeps is the last one it saw,
            // so the error is the only thing that tells the truth about it.
            const std::string& error = outcome.error();
            if (error.empty()) {
                return "The stream ended.";
            }

            // The message of a transport error is a sentence without a period, so
            // one is added here - every report of this function ends the same way.
            if (error.ends_with('.')) {
                return std::format("The stream ended: {}", error);
            }

            return std::format("The stream ended: {}.", error);
        }

        const int status = *outcome;
        if (status == 404) {
            return "There is no match with that id.";
        }

        if (status != 200) {
            return std::format("The stream ended (HTTP {}).", status);
        }

        return {};
    }

} // namespace kf::http
