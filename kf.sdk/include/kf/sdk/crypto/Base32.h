//
// Created for KnightFight client OTP support.
//

#ifndef KF_SDK_CRYPTO_BASE32_HPP
#define KF_SDK_CRYPTO_BASE32_HPP

#include "kf/sdk/Error.hpp"

#include <expected>
#include <span>
#include <string>
#include <string_view>
#include <vector>

namespace kf::crypto {

    [[nodiscard]] auto base32Encode(std::span<const std::byte> in, bool pad = false) -> std::string;
    [[nodiscard]] auto base32Encode(std::string_view in, bool pad = false) -> std::string;
    [[nodiscard]] auto base32Decode(std::string_view in)
        -> kf::Result<std::vector<std::byte>>;

}

#endif //KF_SDK_CRYPTO_BASE32_HPP
