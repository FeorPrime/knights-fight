// The facade: one object that holds the configuration, the transports and the
// session, so that a bot logs in once and then fights.

#include "kf/sdk/Client.hpp"
#include "tests/support/FakeHttpClient.hpp"
#include "tests/support/FakeUdpClient.hpp"

#include <iostream>
#include <memory>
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

void test_the_session_is_kept() {
    auto http = std::make_shared<kf::test::FakeHttpClient>();
    http->responder = [](const std::string&, const std::string&, const std::string&) {
        return kf::http::HttpResponse{403, R"({"result":"denied"})"};
    };
    auto udp = std::make_shared<kf::test::FakeUdpClient>();

    kf::Client client(kf::Config{}, http, udp);

    check(!client.session().has_value(), "there is no session before the login");
    check(!client.login("bot", "secret").has_value(), "the login fails");
    check(!client.session().has_value(), "a failed login leaves no session");
}

void test_the_command_needs_a_session() {
    auto http = std::make_shared<kf::test::FakeHttpClient>();
    auto udp = std::make_shared<kf::test::FakeUdpClient>();

    kf::Client client(kf::Config{}, http, udp);

    const auto sent = client.sendCommand(kf::Command::Move);
    check(!sent.has_value(), "a command without a session is refused");
    check(sent.error().code == kf::ErrorCode::Unauthorised, "the refusal is Unauthorised");
    check(udp->sent.empty(), "nothing was sent");
}

void test_the_lobby_needs_a_session() {
    auto http = std::make_shared<kf::test::FakeHttpClient>();
    auto udp = std::make_shared<kf::test::FakeUdpClient>();

    kf::Client client(kf::Config{}, http, udp);
    const auto joined = client.joinLobby();

    check(!joined.has_value(), "a lobby request without a session is refused");
    check(joined.error().code == kf::ErrorCode::Unauthorised, "the refusal is Unauthorised");
    check(http->calls.empty(), "no request was made");
}

void test_a_token_can_press_ready() {
    auto http = std::make_shared<kf::test::FakeHttpClient>();
    http->responder = [](const std::string&, const std::string&, const std::string&) {
        return kf::http::HttpResponse{200, R"({"success":true,"message":"Ready."})"};
    };
    auto udp = std::make_shared<kf::test::FakeUdpClient>();

    kf::Client client(kf::Config{}, http, udp);
    const auto joined = client.joinLobbyWithToken("a-jwt");

    check(joined.has_value(), "the token joins the lobby");
    check(http->calls.size() == 1, "one request");
    check(http->calls[0].bearerToken == "a-jwt", "the token travels as the bearer token");
}

int main() {
    test_the_session_is_kept();
    test_the_command_needs_a_session();
    test_the_lobby_needs_a_session();
    test_a_token_can_press_ready();

    if (failures > 0) {
        std::cerr << failures << " check(s) failed.\n";
        return 1;
    }
    std::cout << "All checks passed.\n";
    return 0;
}
