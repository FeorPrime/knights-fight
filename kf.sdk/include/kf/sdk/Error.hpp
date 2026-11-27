// The error vocabulary of the SDK. Every public call returns an
// std::expected, so a caller always knows whether it got a value or a
// reason - and the reason is machine-readable, not only a message.

#ifndef KF_SDK_ERROR_HPP
#define KF_SDK_ERROR_HPP

#include <expected>
#include <string>
#include <utility>

namespace kf {

    /// Why a call failed. The HTTP status is mapped onto these, so a caller
    /// can tell a timeout from a conflict without parsing the message.
    enum class ErrorCode {
        Ok = 0,
        Transport,        // the connection itself failed
        HttpStatus,       // the server answered with a status nobody expected
        Crypto,           // encryption, decryption or hashing failed
        Protocol,         // a payload did not match the expected shape
        Timeout,          // the server held the request past the wait
        Conflict,         // 409 - the challenger is already in a live match
        Unauthorised,     // 401 / 403
        NotFound,         // 404
        OutOfMemory,      // the SDK could not allocate - appended last, so the
                          // numbers of the codes above do not move
    };

    /// What went wrong. The message is human-readable and safe to log: it
    /// never carries a secret, a seed, a JWT or a decrypted payload.
    struct Error {
        ErrorCode code{ErrorCode::Ok};
        int httpStatus{0};
        std::string message;

        [[nodiscard]] friend bool operator==(const Error&, const Error&) = default;
    };

    template <class T>
    using Result = std::expected<T, Error>;

    /// Builds an error that carries a message and, when there was one, the
    /// HTTP status the server answered with.
    [[nodiscard]] inline auto makeError(ErrorCode code, std::string message, int httpStatus = 0)
        -> Error
    {
        return Error{.code = code, .httpStatus = httpStatus, .message = std::move(message)};
    }

    /// Maps an HTTP status onto the code that describes it.
    [[nodiscard]] constexpr auto errorCodeForStatus(int status) -> ErrorCode
    {
        switch (status) {
            case 401:
            case 403:
                return ErrorCode::Unauthorised;
            case 404:
                return ErrorCode::NotFound;
            case 408:
                return ErrorCode::Timeout;
            case 409:
                return ErrorCode::Conflict;
            default:
                return ErrorCode::HttpStatus;
        }
    }

} // namespace kf

#endif // KF_SDK_ERROR_HPP
