// The error the crypto primitives report. Private to the SDK's sources: the
// public headers only promise kf::Result<T>.

#ifndef KF_SDK_SRC_CRYPTO_CRYPTOERROR_HPP
#define KF_SDK_SRC_CRYPTO_CRYPTOERROR_HPP

#include "kf/sdk/Error.hpp"

#include <string>
#include <utility>

namespace kf::crypto {

    /// A failure of a crypto primitive. The message never carries key
    /// material, a seed or a plaintext - only what went wrong.
    [[nodiscard]] inline auto cryptoError(std::string message,
                                          ErrorCode code = ErrorCode::Crypto)
        -> std::unexpected<Error>
    {
        return std::unexpected(makeError(code, std::move(message)));
    }

} // namespace kf::crypto

#endif // KF_SDK_SRC_CRYPTO_CRYPTOERROR_HPP
