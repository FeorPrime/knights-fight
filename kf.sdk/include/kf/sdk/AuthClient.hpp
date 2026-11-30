// The auth handshake: the server's public key, the sealed envelope and the
// session that answers it.
//
// The SDK never prints anything: the token, the seed and the decrypted
// payload stay inside the objects.

#ifndef KF_SDK_AUTHCLIENT_HPP
#define KF_SDK_AUTHCLIENT_HPP

#include "kf/sdk/Config.hpp"
#include "kf/sdk/Error.hpp"
#include "kf/sdk/Models.hpp"

#include <memory>
#include <string>

namespace kf {

    namespace crypto {
        class ClientKeyManager;
        class OpensslRsaEncryptor;
    }

    namespace http {
        class IHttpClient;
    }

    class AuthClient {
    public:
        AuthClient(Config config, std::shared_ptr<http::IHttpClient> http);
        ~AuthClient();

        AuthClient(const AuthClient&) = delete;
        AuthClient& operator=(const AuthClient&) = delete;

        /// Registers a challenger. Returns the id the server gave it.
        Result<std::string> createChallenger(const std::string& name, const std::string& secret);

        /// The full handshake. Returns the bearer token and the OTP seed.
        Result<AuthSession> login(const std::string& name, const std::string& secret);

    private:
        /// Fetches the server's public key once and keeps it for the session.
        Result<void> ensureServerKey();

        /// The encrypted body both the create and the login post.
        Result<std::string> sealedEnvelope(const std::string& name, const std::string& secret);

        Config _config;
        std::shared_ptr<http::IHttpClient> _http;
        std::shared_ptr<crypto::OpensslRsaEncryptor> _serverEncryptor;
        std::unique_ptr<crypto::ClientKeyManager> _clientKeyManager;
        bool _serverKeyLoaded{false};
    };

} // namespace kf

#endif // KF_SDK_AUTHCLIENT_HPP
