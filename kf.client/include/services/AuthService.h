//
// Created by Бесхмельницкий Антон on 20.10.2026.
//

#ifndef KF_CLIENT_AUTHSERVICE_H
#define KF_CLIENT_AUTHSERVICE_H

#include "cfg/AppConfig.h"
#include "kf/sdk/crypto/AesGcmDecryptor.h"
#include "kf/sdk/crypto/Base64.h"
#include "kf/sdk/crypto/ClientKeyManager.h"
#include "kf/sdk/crypto/IRsaEncryptor.h"
#include "kf/sdk/http/IHttpClient.hpp"
#include "models/AuthTokenRequest.h"
#include "models/AuthTokenResponse.h"
#include "services/KeyService.h"
#include <expected>
#include <memory>
#include <string>

namespace services {

    class AuthService {
    public:
        AuthService(std::shared_ptr<kf::http::IHttpClient> http,
                    std::shared_ptr<kf::crypto::IRsaEncryptor> serverEncryptor,
                    std::shared_ptr<kf::crypto::ClientKeyManager> clientKeyManager,
                    std::shared_ptr<services::KeyService> keyService,
                    cfg::AppConfig cfg);

        // Performs the full login handshake and returns the decrypted JWT token
        auto login(const std::string& challengerName, const std::string& secret)
            -> std::expected<models::AuthLoginResult, std::string>;

        // Returns the stored JWT token for subsequent requests
        [[nodiscard]] auto getToken() const -> std::optional<std::string>;

    private:
        std::shared_ptr<kf::http::IHttpClient> http_;
        std::shared_ptr<kf::crypto::IRsaEncryptor> serverEncryptor_;
        std::shared_ptr<kf::crypto::ClientKeyManager> clientKeyManager_;
        std::shared_ptr<services::KeyService> keyService_;
        cfg::AppConfig cfg_;
        std::optional<std::string> jwtToken_;
    };

}

#endif //KF_CLIENT_AUTHSERVICE_H
