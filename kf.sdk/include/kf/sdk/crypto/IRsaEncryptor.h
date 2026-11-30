//
// Created by Бесхмельницкий Антон on 19.10.2026.
//

#ifndef KF_SDK_CRYPTO_IRSAENCRYPTOR_HPP
#define KF_SDK_CRYPTO_IRSAENCRYPTOR_HPP

#include "kf/sdk/Error.hpp"

#include <cstddef>
#include <expected>
#include <span>
#include <string>
#include <string_view>
#include <vector>

namespace kf::crypto {

    class IRsaEncryptor {
    public:
        virtual ~IRsaEncryptor() = default;

        // Load a PEM-encoded public key. Lifetime: session.
        virtual auto loadPublicKeyPem(std::string_view pem)
            -> kf::Result<void> = 0;

        // RSA-OAEP with SHA-256 (both OAEP hash and MGF1).
        [[nodiscard]] virtual auto encrypt(std::span<const std::byte> plaintext)
            -> kf::Result<std::vector<std::byte>> = 0;
    };

}

#endif //KF_SDK_CRYPTO_IRSAENCRYPTOR_HPP
