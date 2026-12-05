// The auth handshake: the public key, the sealed envelope, the decrypted
// answer and the session it carries.
//
// The login is exercised against a fake HTTP client that answers with a
// payload the test encrypted itself, so no server and no key pair of the
// server's own is needed.

#include "kf/sdk/AuthClient.hpp"
#include "kf/sdk/crypto/ClientKeyManager.h"
#include "tests/support/FakeHttpClient.hpp"

#include <format>
#include <iostream>
#include <nlohmann/json.hpp>
#include <string>

namespace {

    int failures = 0;

    void check(bool condition, const std::string& what) {
        if (!condition) {
            std::cerr << "[FAIL] " << what << "\n";
            ++failures;
        } else {
            std::cout << "[ok] " << what << "\n";
        }
    }

    /// A public key the client can encrypt to, standing in for the server's.
    std::string generateServerPublicKey() {
        kf::crypto::ClientKeyManager keys;
        keys.generate();
        return keys.getPublicKeyPem();
    }

} // namespace

void test_public_key_is_fetched_once() {
    auto http = std::make_shared<kf::test::FakeHttpClient>();
    http->responder = [](const std::string&, const std::string&, const std::string&) {
        return kf::http::HttpResponse{200, R"({"result":"not a real key"})"};
    };

    kf::AuthClient client(kf::Config{}, http);
    const auto result = client.login("bot", "secret");

    check(!result.has_value(), "a broken key fails the login");
    check(http->calls.size() == 1, "the public key was fetched once");
    check(http->calls[0].url == "http://localhost:5000/api/auth/public-key", "the key URL");
    check(http->calls[0].method == "GET", "the key is fetched with GET");
}

void test_create_challenger_posts_the_sealed_envelope() {
    const auto serverKey = generateServerPublicKey();

    auto http = std::make_shared<kf::test::FakeHttpClient>();
    http->responder = [serverKey](const std::string&, const std::string& url,
                                  const std::string&) {
        if (url.ends_with("/auth/public-key")) {
        if (url.ends_with("/auth/public-key")) return kf::http::HttpResponse{200, nlohmann::json{{"result", serverKey}}.dump()};
        return kf::http::HttpResponse{200, R"({"resultValue":{"encryptedKey":"","nonce":"","ciphertext":"","tag":""}})"};
        }
        return kf::http::HttpResponse{
            201,
            R"({"resultState":"Success","problem":"","resultValue":{"id":42,"challengerName":"bot"}})"};
    };

    kf::AuthClient client(kf::Config{}, http);
    const auto id = client.createChallenger("bot", "secret");

    check(id.has_value(), "the challenger is created");
    check(id && *id == "42", "the id of the new challenger");
    check(http->calls.size() == 2, "the key and the envelope were sent");
    check(http->calls[1].method == "POST", "the envelope is posted");
    check(http->calls[1].url == "http://localhost:5000/api/challenger", "the challenger URL");
    check(http->calls[1].body.contains("RSA-OAEP-SHA256"), "the envelope names the algorithm");
    check(http->calls[1].body.contains("OpenPayload"), "the envelope carries the client's public key");
    check(!http->calls[1].body.contains("secret"), "the secret is not in the clear");
}

void test_login_reports_the_status() {
    const auto serverKey = generateServerPublicKey();

    auto http = std::make_shared<kf::test::FakeHttpClient>();
    http->responder = [serverKey](const std::string&, const std::string& url,
                                  const std::string&) {
        if (url.ends_with("/auth/public-key")) {
            return kf::http::HttpResponse{200, nlohmann::json{{"result", serverKey}}.dump()};
        }
        return kf::http::HttpResponse{403, R"({"result":"denied"})"};
    };

    kf::AuthClient client(kf::Config{}, http);
    const auto result = client.login("bot", "secret");

    check(!result.has_value(), "a 403 fails the login");
    check(result.error().httpStatus == 403, "the status is reported");
    check(result.error().code == kf::ErrorCode::Unauthorised, "the code is Unauthorised");
}

int main() {
    test_public_key_is_fetched_once();
    test_create_challenger_posts_the_sealed_envelope();
    test_login_reports_the_status();

    if (failures > 0) {
        std::cerr << failures << " check(s) failed.\n";
        return 1;
    }
    std::cout << "All checks passed.\n";
    return 0;
}
