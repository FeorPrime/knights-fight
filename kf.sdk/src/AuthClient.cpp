#include "kf/sdk/AuthClient.hpp"

#include "kf/sdk/crypto/AesGcmDecryptor.h"
#include "kf/sdk/crypto/Base64.h"
#include "kf/sdk/crypto/ClientKeyManager.h"
#include "kf/sdk/crypto/OpensslRsaEncryptor.h"
#include "kf/sdk/http/IHttpClient.hpp"

#include <format>
#include <nlohmann/json.hpp>
#include <span>

namespace kf {

    namespace {
        constexpr std::string_view jwtPrefix = "JWT:";
        constexpr std::string_view otpSeparator = "__OTP:";

        /// The decrypted answer carries the token and the seed in one string.
        auto splitLoginPayload(const std::string& payload) -> Result<AuthSession> {
            if (!payload.starts_with(jwtPrefix)) {
                return std::unexpected(makeError(ErrorCode::Protocol,
                                                 "The login payload does not start with JWT:"));
            }

            const auto otpPos = payload.find(otpSeparator);
            if (otpPos == std::string::npos) {
                return std::unexpected(makeError(ErrorCode::Protocol,
                                                 "The login payload does not contain __OTP:"));
            }

            auto jwt = payload.substr(jwtPrefix.size(), otpPos - jwtPrefix.size());
            auto seed = payload.substr(otpPos + otpSeparator.size());

            if (jwt.empty()) {
                return std::unexpected(makeError(ErrorCode::Protocol, "The JWT part is empty"));
            }
            if (seed.empty()) {
                return std::unexpected(makeError(ErrorCode::Protocol, "The OTP part is empty"));
            }

            return AuthSession{
                .name = {},
                .jwt = std::move(jwt),
                .otpSeed = std::move(seed),
                .udpHost = {}
            };
        }

        /// The API answers the public key as a JSON string, as a
        /// {"result": "<pem>"} object, or - from an older revision - as the
        /// bare PEM text. All three are accepted, so the handshake does not
        /// depend on the wrapper of the day.
        auto readPublicKey(const std::string& body) -> Result<std::string> {
            const auto parsed = nlohmann::json::parse(body, nullptr, false);
            if (parsed.is_discarded()) {
                if (body.find("BEGIN PUBLIC KEY") == std::string::npos) {
                    return std::unexpected(makeError(
                        ErrorCode::Protocol, "The public key response is not a PEM key"));
                }
                return body;
            }
            if (parsed.is_string()) {
                return parsed.get<std::string>();
            }
            if (parsed.is_object() && parsed.contains("result") && parsed["result"].is_string()) {
                return parsed["result"].get<std::string>();
            }
            return std::unexpected(makeError(
                ErrorCode::Protocol, "The public key response has no 'result' field"));
        }

        /// The id of the challenger a create response carries. The API answers
        /// with an ExceptResult: {"resultValue":{"id":42,...}}.
        auto readChallengerId(const nlohmann::json& parsed) -> Result<std::string> {
            if (!parsed.is_object()) {
                return std::unexpected(makeError(ErrorCode::Protocol,
                                                 "The challenger response is not an object"));
            }
            if (parsed.contains("resultState") && parsed["resultState"] == "Error") {
                const auto problem = parsed.find("problem");
                return std::unexpected(makeError(ErrorCode::Protocol,
                    problem != parsed.end() && problem->is_string()
                        ? problem->get<std::string>() : "The server refused the challenger"));
            }

            if (!parsed.contains("resultValue") && !parsed.contains("result")) {
                return std::unexpected(makeError(ErrorCode::Protocol,
                                                 "The challenger response has no result"));
            }
            const auto& resultValue = parsed.contains("resultValue")
                ? parsed["resultValue"]
                : parsed["result"];
            if (!resultValue.is_object() || !resultValue.contains("id")) {
                return std::unexpected(makeError(ErrorCode::Protocol,
                                                 "The challenger response has no id"));
            }

            const auto& id = resultValue["id"];
            if (id.is_number_integer()) {
                return std::to_string(id.get<long long>());
            }
            if (id.is_string()) {
                return id.get<std::string>();
            }
            return std::unexpected(makeError(ErrorCode::Protocol,
                                             "The challenger id is neither a number nor a string"));
        }
    } // namespace

    AuthClient::AuthClient(Config config, std::shared_ptr<http::IHttpClient> http)
        : _config(std::move(config)),
          _http(std::move(http)),
          _serverEncryptor(std::make_shared<crypto::OpensslRsaEncryptor>()),
          _clientKeyManager(std::make_unique<crypto::ClientKeyManager>())
    {
    }

    AuthClient::~AuthClient() = default;

    auto AuthClient::fetchServerKey() -> Result<void> {
        const auto response = _http->get(_config.publicKeyUrl);
        if (!response) {
            return std::unexpected(response.error());
        }
        if (response->status < 200 || response->status >= 300) {
            return std::unexpected(makeError(errorCodeForStatus(response->status),
                                             std::format("Cannot read the public key (HTTP {}).",
                                                         response->status),
                                             response->status));
        }

        const auto pem = readPublicKey(response->body);
        if (!pem) {
            return std::unexpected(pem.error());
        }

        if (const auto loaded = _serverEncryptor->loadPublicKeyPem(*pem); !loaded) {
            return std::unexpected(loaded.error());
        }

        return {};
    }

    auto AuthClient::sealedEnvelope(const std::string& name, const std::string& secret)
        -> Result<std::string>
    {
        if (const auto key = fetchServerKey(); !key) {
            return std::unexpected(key.error());
        }

        if (const auto generated = _clientKeyManager->generate(); !generated) {
            return std::unexpected(generated.error());
        }

        // The inner request is plain JSON with the PascalCase property names
        // the API deserializes it with.
        const nlohmann::json inner{
            {"ChallengerName", name},
            {"Secret", secret}
        };
        const auto innerJson = inner.dump();

        const auto encrypted = _serverEncryptor->encrypt(
            std::as_bytes(std::span{innerJson.data(), innerJson.size()}));
        if (!encrypted) {
            return std::unexpected(encrypted.error());
        }

        nlohmann::json envelope;
        envelope["Algorithm"] = "RSA-OAEP-SHA256";
        envelope["Version"] = "1.0";
        envelope["Payload"] = crypto::base64Encode(
            std::as_bytes(std::span{encrypted->data(), encrypted->size()}));
        envelope["OpenPayload"] = _clientKeyManager->getPublicKeyPem();

        return envelope.dump();
    }

    auto AuthClient::createChallenger(const std::string& name, const std::string& secret)
        -> Result<std::string>
    {
        const auto envelope = sealedEnvelope(name, secret);
        if (!envelope) {
            return std::unexpected(envelope.error());
        }

        const auto response = _http->post(_config.challengerUrl, *envelope, "application/json");
        if (!response) {
            return std::unexpected(response.error());
        }
        if (response->status < 200 || response->status >= 300) {
            return std::unexpected(makeError(errorCodeForStatus(response->status),
                                             std::format("Cannot create the challenger (HTTP {}).",
                                                         response->status),
                                             response->status));
        }

        const auto parsed = nlohmann::json::parse(response->body, nullptr, false);
        if (parsed.is_discarded()) {
            return std::unexpected(makeError(ErrorCode::Protocol,
                                             "The challenger response is not valid JSON"));
        }
        return readChallengerId(parsed);
    }

    auto AuthClient::login(const std::string& name, const std::string& secret) -> Result<AuthSession> {
        const auto envelope = sealedEnvelope(name, secret);
        if (!envelope) {
            return std::unexpected(envelope.error());
        }

        const auto response = _http->post(_config.loginUrl, *envelope, "application/json");
        if (!response) {
            return std::unexpected(response.error());
        }
        if (response->status < 200 || response->status >= 300) {
            return std::unexpected(makeError(errorCodeForStatus(response->status),
                                             std::format("Authentication failed (HTTP {}).",
                                                         response->status),
                                             response->status));
        }

        const auto parsed = nlohmann::json::parse(response->body, nullptr, false);
        if (parsed.is_discarded()) {
            return std::unexpected(makeError(ErrorCode::Protocol,
                                             "The login response is not valid JSON"));
        }

        if (!parsed.contains("resultValue") || !parsed["resultValue"].is_object()) {
            return std::unexpected(makeError(ErrorCode::Protocol,
                                             "The login response has no resultValue"));
        }

        const auto& result = parsed["resultValue"];
        if (!result.is_object() || !result.contains("encryptedKey") ||
            !result.contains("nonce") || !result.contains("ciphertext") ||
            !result.contains("tag")) {
            return std::unexpected(makeError(ErrorCode::Protocol,
                                             "The login response is missing its fields"));
        }

        const auto encryptedKey = crypto::base64Decode(result["encryptedKey"].get<std::string>());
        const auto nonce = crypto::base64Decode(result["nonce"].get<std::string>());
        const auto ciphertext = crypto::base64Decode(result["ciphertext"].get<std::string>());
        const auto tag = crypto::base64Decode(result["tag"].get<std::string>());
        if (!encryptedKey || !nonce || !ciphertext || !tag) {
            return std::unexpected(makeError(ErrorCode::Crypto,
                                             "Cannot decode the base64 fields of the login response"));
        }

        const auto aesKey = _clientKeyManager->decrypt(*encryptedKey);
        if (!aesKey) {
            return std::unexpected(aesKey.error());
        }

        const auto plaintext = crypto::AesGcmDecryptor::decrypt(
            std::as_bytes(std::span{aesKey->data(), aesKey->size()}),
            std::as_bytes(std::span{nonce->data(), nonce->size()}),
            std::as_bytes(std::span{ciphertext->data(), ciphertext->size()}),
            std::as_bytes(std::span{tag->data(), tag->size()}));
        if (!plaintext) {
            return std::unexpected(plaintext.error());
        }

        auto session = splitLoginPayload(*plaintext);
        if (!session) {
            return std::unexpected(session.error());
        }

        // The session carries the challenger's name: the UDP packet carries the
        // name, not the token.
        session->name = name;
        if (result.contains("udp_host") && result["udp_host"].is_string()) {
            session->udpHost = result["udp_host"].get<std::string>();
        }
        if (session->udpHost.empty()) {
            return std::unexpected(makeError(ErrorCode::Protocol, "The login response has no udp_host"));
        }
        return session;
    }

} // namespace kf
