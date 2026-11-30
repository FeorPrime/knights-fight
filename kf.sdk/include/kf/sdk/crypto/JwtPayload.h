//
// Created by Бесхмельницкий Антон on 07.11.2026.
//

#ifndef KF_SDK_CRYPTO_JWTPAYLOAD_HPP
#define KF_SDK_CRYPTO_JWTPAYLOAD_HPP

#include "kf/sdk/Error.hpp"

#include <expected>
#include <string>
#include <string_view>

namespace kf::crypto {

    /// Reads the "sub" claim of a JWT - the id of the challenger it was issued for.
    [[nodiscard]] auto extractSubject(std::string_view jwt) -> kf::Result<long>;

}

#endif //KF_SDK_CRYPTO_JWTPAYLOAD_HPP
