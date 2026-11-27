#ifndef KF_CLIENT_SSECLIENT_H
#define KF_CLIENT_SSECLIENT_H

#include "http/SseOutcome.h"

#include <functional>
#include <string>
#include <string_view>

namespace http {

    /// Reads a Server-Sent Events stream and hands every frame to a callback.
    class SseClient {
    public:
        /// The view is only valid for the call - copy the frame to keep it.
        using FrameHandler = std::function<void(std::string_view frame)>;

        SseClient(std::string url, FrameHandler handler);

        /// Reads the stream until it ends. It blocks for as long as the server keeps
        /// the connection open, so it belongs on a thread of its own.
        ///
        /// The outcome carries the HTTP status the server answered - 200 when the
        /// stream ran, 404 for a match that does not exist, 0 when the server was
        /// never reached - or the transport error that ended the transfer. cpr
        /// fills the error from the curl error code only, so a 404 arrives with
        /// `error.code == cpr::ErrorCode::OK` and is told apart from a connection
        /// that died. See `describeStreamOutcome` for the rules the callers use.
        [[nodiscard]] auto run() -> SseOutcome;

    private:
        std::string _url;
        FrameHandler _handler;
    };

}

#endif //KF_CLIENT_SSECLIENT_H
