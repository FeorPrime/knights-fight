//
// Created by Бесхмельницкий Антон on 19.10.2026.
//

#ifndef KF_SDK_CRYPTO_OPENSSLRSAENCRYPTOR_HPP
#define KF_SDK_CRYPTO_OPENSSLRSAENCRYPTOR_HPP

#include "kf/sdk/Error.hpp"

#include "kf/sdk/crypto/IRsaEncryptor.h"
#include <cstddef>
#include <openssl/evp.h>
#include <memory>

namespace kf::crypto {

    class OpensslRsaEncryptor final : public IRsaEncryptor {
    public:
        OpensslRsaEncryptor() = default;
        ~OpensslRsaEncryptor() override;

        OpensslRsaEncryptor(const OpensslRsaEncryptor&) = delete;
        OpensslRsaEncryptor& operator=(const OpensslRsaEncryptor&) = delete;

        auto loadPublicKeyPem(std::string_view pem)
            -> kf::Result<void> override;

        [[nodiscard]] auto encrypt(std::span<const std::byte> plaintext)
            -> kf::Result<std::vector<std::byte>> override;

    private:
        struct PkeyDeleter { void operator()(EVP_PKEY* p) const; };
        std::unique_ptr<EVP_PKEY, PkeyDeleter> key_;
    };

}

#endif //KF_SDK_CRYPTO_OPENSSLRSAENCRYPTOR_HPP
