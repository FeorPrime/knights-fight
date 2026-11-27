#ifndef KF_SDK_HTTP_SSEOUTCOME_HPP
#define KF_SDK_HTTP_SSEOUTCOME_HPP

#include <expected>
#include <string>

namespace kf::http {

    /// What a finished stream run reports: the HTTP status the server answered,
    /// or the transport error that ended the transfer.
    ///
    /// The status is 200 when the stream ran, 404 for a match that does not
    /// exist, and any other code the server answered. A transport error - a
    /// refused connection, a reset in the middle of the stream - replaces the
    /// status: libcurl keeps the last status it saw, so a stream that died
    /// half way still says 200, and only the error tells the truth about it.
    using SseOutcome = std::expected<int, std::string>;

    /// Turns the outcome of a stream run into the message that reports it.
    /// An empty message means the stream ended well and there is nothing to say.
    ///
    /// The rules:
    /// - a 404 means there is no match with that id;
    /// - any other status means the stream ended with that HTTP status;
    /// - a transport error means the connection died - the message of the error
    ///   says what happened. That is the case of a stream that was reset after
    ///   its headers arrived: the status is still 200, and only the error tells
    ///   that the stream never finished.
    [[nodiscard]] auto describeStreamOutcome(const SseOutcome& outcome) -> std::string;

} // namespace kf::http

#endif // KF_SDK_HTTP_SSEOUTCOME_HPP
