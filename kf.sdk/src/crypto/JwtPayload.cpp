//
// Created by Бесхмельницкий Антон on 07.11.2026.
//

#include "kf/sdk/crypto/JwtPayload.h"
#include "CryptoError.hpp"
#include "kf/sdk/crypto/Base64.h"
#include <nlohmann/json.hpp>

namespace kf::crypto {

    auto extractSubject(std::string_view jwt) -> kf::Result<long> {
        const auto firstDot = jwt.find('.');
        if (firstDot == std::string_view::npos) return cryptoError("JWT has no payload part", ErrorCode::Protocol);

        const auto secondDot = jwt.find('.', firstDot + 1);
        if (secondDot == std::string_view::npos) return cryptoError("JWT payload is not terminated", ErrorCode::Protocol);

        const auto payload = base64UrlDecode(jwt.substr(firstDot + 1, secondDot - firstDot - 1));
        if (!payload) return std::unexpected(payload.error());

        const auto json = nlohmann::json::parse(*payload, nullptr, false);
        if (json.is_discarded()) return cryptoError("JWT payload is not valid JSON", ErrorCode::Protocol);

        if (!json.contains("sub")) return cryptoError("JWT payload has no 'sub' claim", ErrorCode::Protocol);

        // AuthService issues "sub" as a string, but a numeric one is accepted too.
        const auto& subject = json["sub"];
        if (subject.is_string()) {
            try {
                return static_cast<long>(std::stoll(subject.get<std::string>()));
            } catch (const std::exception&) {
                return cryptoError("JWT 'sub' claim is not a number", ErrorCode::Protocol);
            }
        }
        if (subject.is_number_integer()) {
            return subject.get<long>();
        }
        return cryptoError("JWT 'sub' claim is not a number", ErrorCode::Protocol);
    }

}
