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

    check(config.baseUrl == "http://localhost:5000/api", "the development base URL");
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

    check(config.publicKeyUrl == "http://example.test/api/auth/public-key",
          "another base URL derives the endpoints");
    check(config.matchStateUrlFor("abc") == "http://example.test/api/match/abc/state",
          "the match state URL carries the id");
    check(config.matchStreamUrlFor("abc") == "http://example.test/api/match/abc/stream",
          "the match stream URL carries the id");
}

int main() {
    test_error_codes();
    test_config_defaults();
    test_config_match_urls();

    if (failures > 0) {
        std::cerr << failures << " check(s) failed.\n";
        return 1;
    }
    std::cout << "All checks passed.\n";
    return 0;
}
