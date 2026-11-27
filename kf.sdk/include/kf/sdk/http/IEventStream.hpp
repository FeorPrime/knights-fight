// The Server-Sent Events stream the API serves for a match.
//
// The interface is the seam: the match stream of the SDK reads through it, so
// a test can push frames without a server, and the cpr implementation stays
// the one that talks to the network.

#ifndef KF_SDK_HTTP_IEVENTSTREAM_HPP
#define KF_SDK_HTTP_IEVENTSTREAM_HPP

#include "kf/sdk/http/SseOutcome.hpp"

#include <functional>
#include <string_view>

namespace kf::http {

    class IEventStream {
    public:
        virtual ~IEventStream() = default;

        /// The handler receives the payload of every frame. It runs on the
        /// thread that called run().
        using FrameHandler = std::function<void(std::string_view frame)>;

        /// Reads the stream until it ends. It blocks for as long as the server
        /// keeps the connection open, so it belongs on a thread of its own.
        ///
        /// The outcome carries the HTTP status the server answered - 200 when
        /// the stream ran, 404 for a match that does not exist, 0 when the
        /// server was never reached - or the transport error that ended the
        /// transfer. A transport error replaces the status on purpose:
        /// libcurl keeps the last status it saw, so a stream that died half
        /// way still says 200, and only the error tells the truth.
        [[nodiscard]] virtual auto run(const FrameHandler& handler) -> SseOutcome = 0;
    };

} // namespace kf::http

#endif // KF_SDK_HTTP_IEVENTSTREAM_HPP
