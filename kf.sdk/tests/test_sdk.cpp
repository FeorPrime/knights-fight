// The foundations of the SDK: the error vocabulary and the configuration
// that resolves the endpoints.
//
// The checks do not use assert: a release build defines NDEBUG, and assert
// would compile the whole file away.

#include "kf/sdk/Config.hpp"
#include "kf/sdk/Error.hpp"

#include <iostream>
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

} // namespace

void test_error_codes() {
    check(kf::errorCodeForStatus(401) == kf::ErrorCode::Unauthorised, "401 is Unauthorised");
    check(kf::errorCodeForStatus(403) == kf::ErrorCode::Unauthorised, "403 is Unauthorised");
    check(kf::errorCodeForStatus(404) == kf::ErrorCode::NotFound, "404 is NotFound");
    check(kf::errorCodeForStatus(408) == kf::ErrorCode::Timeout, "408 is Timeout");
    check(kf::errorCodeForStatus(409) == kf::ErrorCode::Conflict, "409 is Conflict");
    check(kf::errorCodeForStatus(500) == kf::ErrorCode::HttpStatus, "500 is HttpStatus");

    const auto error = kf::makeError(kf::ErrorCode::Timeout, "no opponent", 408);
    check(error.code == kf::ErrorCode::Timeout, "the code survives");
    check(error.httpStatus == 408, "the status survives");
    check(error.message == "no opponent", "the message survives");
}

void test_config_defaults() {
    const kf::Config config;

    check(config.baseUrl() == "http://localhost:5000/api", "the development base URL");
    check(config.publicKeyUrl == "http://localhost:5000/api/auth/public-key", "the public key URL");
    check(config.loginUrl == "http://localhost:5000/api/auth/login", "the login URL");
    check(config.challengerUrl == "http://localhost:5000/api/challenger", "the challenger URL");
    check(config.lobbyUrl == "http://localhost:5000/api/lobby", "the lobby URL");
    check(config.lobbyStatusUrl == "http://localhost:5000/api/lobby/status", "the lobby status URL");
    check(config.udpHost == "127.0.0.1", "the UDP host");
    check(config.udpPort == 5050, "the UDP port");
}

void test_config_match_urls() {
    auto config = kf::Config("http://example.test/api");

    check(config.baseUrl() == "http://example.test/api", "the custom base URL is kept");
    check(config.publicKeyUrl == "http://example.test/api/auth/public-key",
          "another base URL derives the public key URL");
    check(config.loginUrl == "http://example.test/api/auth/login",
          "another base URL derives the login URL");
    check(config.challengerUrl == "http://example.test/api/challenger",
          "another base URL derives the challenger URL");
    check(config.lobbyUrl == "http://example.test/api/lobby",
          "another base URL derives the lobby URL");
    check(config.lobbyStatusUrl == "http://example.test/api/lobby/status",
          "another base URL derives the lobby status URL");
    check(config.matchStateUrlFor("abc") == "http://example.test/api/match/abc/state",
          "the match state URL carries the id");
    check(config.matchStreamUrlFor("abc") == "http://example.test/api/match/abc/stream",
          "the match stream URL carries the id");
}

void test_set_base_url_rederives_every_endpoint() {
    auto config = kf::Config();

    config.udpHost = "10.0.0.5";
    config.udpPort = 5051;

    config.setBaseUrl("http://other.test/api");

    check(config.baseUrl() == "http://other.test/api", "the base URL is replaced");
    check(config.publicKeyUrl == "http://other.test/api/auth/public-key",
          "the public key URL is re-derived");
    check(config.loginUrl == "http://other.test/api/auth/login",
          "the login URL is re-derived");
    check(config.challengerUrl == "http://other.test/api/challenger",
          "the challenger URL is re-derived");
    check(config.lobbyUrl == "http://other.test/api/lobby",
          "the lobby URL is re-derived");
    check(config.lobbyStatusUrl == "http://other.test/api/lobby/status",
          "the lobby status URL is re-derived");
    check(config.matchStateUrl == "http://other.test/api/match/{id}/state",
          "the match state template is re-derived");
    check(config.matchStreamUrl == "http://other.test/api/match/{id}/stream",
          "the match stream template is re-derived");
    check(config.matchStateUrlFor("abc") == "http://other.test/api/match/abc/state",
          "the re-derived match state URL carries the id");
    check(config.matchStreamUrlFor("abc") == "http://other.test/api/match/abc/stream",
          "the re-derived match stream URL carries the id");
    check(config.udpHost == "10.0.0.5", "the UDP host survives the re-derivation");
    check(config.udpPort == 5051, "the UDP port survives the re-derivation");
}

int main() {
    test_error_codes();
    test_config_defaults();
    test_config_match_urls();
    test_set_base_url_rederives_every_endpoint();

    if (failures > 0) {
        std::cerr << failures << " check(s) failed.\n";
        return 1;
    }
    std::cout << "All checks passed.\n";
    return 0;
}
