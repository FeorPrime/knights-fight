#include "http/SseClient.h"
#include "kf/sdk/http/SseFrameParser.hpp"

#include <cpr/cpr.h>

namespace http {

    SseClient::SseClient(std::string url, FrameHandler handler)
        : _url(std::move(url)), _handler(std::move(handler)) {}

    auto SseClient::run() -> kf::http::SseOutcome
    {
        kf::http::SseFrameParser parser;

        // CPR hands the received chunks to the callback as they arrive. The callback
        // returning false would abort the transfer, so it always returns true.
        const auto response = cpr::Get(
            cpr::Url{_url},
            cpr::Header{{"Accept", "text/event-stream"}},
            cpr::WriteCallback{[&parser, this](std::string data, intptr_t) {
                for (const auto& frame : parser.feed(data)) {
                    _handler(frame);
                }
                return true;
            }},
            // A timeout of zero is no timeout - the stream stays open for as long
            // as the match lasts.
            cpr::Timeout{0}
        );

        // cpr fills `error` from the curl error code only - an HTTP status never
        // reaches it. A 404 therefore arrives with `error.code == OK`, and only a
        // real transport failure - a refused connection, a stream that was reset
        // in the middle - lands here. The status is kept out of this branch on
        // purpose: libcurl keeps the last status it saw, so a stream that died
        // half way still says 200, and the error is what tells the truth.
        if (response.error.code != cpr::ErrorCode::OK) {
            return std::unexpected(response.error.message);
        }

        return static_cast<int>(response.status_code);
    }

}
