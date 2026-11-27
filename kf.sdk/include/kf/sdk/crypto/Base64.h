//
// Created by Бесхмельницкий Антон on 19.10.2026.
//

#ifndef KF_SDK_CRYPTO_BASE64_HPP
#define KF_SDK_CRYPTO_BASE64_HPP

#include <expected>
#include <span>
#include <string>
#include <string_view>
#include <vector>

namespace kf::crypto {

    [[nodiscard]] auto base64Encode(std::span<const std::byte> in) -> std::string;
    [[nodiscard]] auto base64Encode(std::string_view in) -> std::string;
    [[nodiscard]] auto base64Decode(std::string_view in)
        -> std::expected<std::vector<std::byte>, std::string>;
    /// Decodes base64url (the JWT flavour): '-' and '_' stand in for '+' and '/'.
    [[nodiscard]] auto base64UrlDecode(std::string_view in)
        -> std::expected<std::string, std::string>;

}

#endif //KF_SDK_CRYPTO_BASE64_HPP
