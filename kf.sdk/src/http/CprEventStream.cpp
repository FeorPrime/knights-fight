#include "kf/sdk/http/CprEventStream.hpp"
#include "kf/sdk/http/SseFrameParser.hpp"

#include <cpr/cpr.h>

#include <new>
#include <utility>

namespace kf::http {

    CprEventStream::CprEventStream(std::string url) : _url(std::move(url)) {}

    auto CprEventStream::run(const FrameHandler& handler) -> SseOutcome {
        SseFrameParser parser;

        try {
            // CPR hands the received chunks to the callback as they arrive. The
            // callback returning false would abort the transfer, so it always
            // returns true.
            const auto response = cpr::Get(
                cpr::Url{_url},
                cpr::Header{{"Accept", "text/event-stream"}},
                cpr::WriteCallback{[&parser, &handler](std::string data, intptr_t) {
                    try {
                        for (const auto& frame : parser.feed(data)) {
                            handler(frame);
                        }
                    } catch (...) {
                        // The handler runs inside a libcurl write callback: an
                        // exception that unwinds through the C frames is
                        // undefined behaviour, so nothing may escape here.
                    }
                    return true;
                }},
                // A timeout of zero is no timeout - the stream stays open for as
                // long as the match lasts.
                cpr::Timeout{0}
            );

            // cpr fills `error` from the curl error code only - an HTTP status
            // never reaches it. A 404 therefore arrives with `error.code == OK`,
            // and only a real transport failure - a refused connection, a stream
            // that was reset in the middle - lands here.
            if (response.error.code != cpr::ErrorCode::OK) {
                return std::unexpected(response.error.message);
            }

            return static_cast<int>(response.status_code);
        } catch (const std::bad_alloc&) {
            return std::unexpected("The SDK ran out of memory.");
        } catch (...) {
            return std::unexpected("The stream could not be read.");
        }
    }

} // namespace kf::http
