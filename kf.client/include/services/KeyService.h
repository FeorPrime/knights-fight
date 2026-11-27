//
// Created by Бесхмельницкий Антон on 19.10.2026.
//

#ifndef KF_CLIENT_KEYSERVICE_H
#define KF_CLIENT_KEYSERVICE_H

#include "cfg/AppConfig.h"
#include "kf/sdk/crypto/IRsaEncryptor.h"
#include "kf/sdk/http/IHttpClient.hpp"
#include "models/PublicKey.h"
#include <expected>
#include <memory>
#include <optional>
#include <string>

namespace services {

    // Fetches the public key once and caches it for the session.
    class KeyService {
    public:
        KeyService(std::shared_ptr<kf::http::IHttpClient> http,
                   std::shared_ptr<kf::crypto::IRsaEncryptor> encryptor,
                   cfg::AppConfig cfg);

        // Fetches + caches. Idempotent.
        auto ensureLoaded() -> std::expected<void, std::string>;

        [[nodiscard]] auto current() const -> std::optional<models::PublicKey>;

    private:
        std::shared_ptr<kf::http::IHttpClient> http_;
        std::shared_ptr<kf::crypto::IRsaEncryptor> encryptor_;
        cfg::AppConfig cfg_;
        std::optional<models::PublicKey> cached_;
    };

}

#endif //KF_CLIENT_KEYSERVICE_H
