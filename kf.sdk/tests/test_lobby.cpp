// The lobby: the long poll that waits for an opponent, and the status it
// reports. The answers come from a fake HTTP client, so no server and no
// waiting is needed.

#include "kf/sdk/LobbyClient.hpp"
#include "tests/support/FakeHttpClient.hpp"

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

    const kf::AuthSession SESSION{.name = "bot", .jwt = "token", .otpSeed = "seed", .udpHost = {}};

} // namespace

void test_join_posts_the_ready_request() {
    auto http = std::make_shared<kf::test::FakeHttpClient>();
    http->responder = [](const std::string&, const std::string&, const std::string&) {
        return kf::http::HttpResponse{
            200,
            R"({"success":true,"message":"Match 1 started: bot vs foe.","matchId":"1","opponent":"foe"})"};
    };

    kf::LobbyClient client(kf::Config{}, http);
    const auto joined = client.join(SESSION);

    check(joined.has_value(), "the join succeeds");
    check(joined && joined->matchId == "1", "the match id");
    check(joined && joined->opponent == "foe", "the opponent");
    check(http->calls.size() == 1, "one request");
    check(http->calls[0].method == "POST", "the ready request is a POST");
    check(http->calls[0].url == "http://localhost:5000/api/lobby", "the lobby URL");
    check(http->calls[0].bearerToken == "token", "the session token travels as the bearer token");
    check(http->calls[0].body.contains("\"isReady\":true"), "the request asks to be ready");
}

void test_unready_posts_the_flag() {
    auto http = std::make_shared<kf::test::FakeHttpClient>();
    http->responder = [](const std::string&, const std::string&, const std::string&) {
        return kf::http::HttpResponse{
            200, R"({"success":true,"message":"Challenger bot status updated to unready."})"};
    };

    kf::LobbyClient client(kf::Config{}, http);
    const auto joined = client.join(SESSION, false);

    check(joined.has_value(), "the unready request succeeds");
    check(http->calls[0].body.contains("\"isReady\":false"), "the request asks to be unready");
}

void test_join_maps_the_statuses() {
    const auto joinWith = [](int status, const std::string& body) {
        auto http = std::make_shared<kf::test::FakeHttpClient>();
        auto* raw = http.get();
        http->responder = [status, body](const std::string&, const std::string&,
                                         const std::string&) {
            return kf::http::HttpResponse{status, body};
        };
        kf::LobbyClient client(kf::Config{}, http);
        (void)raw;
        return client.join(SESSION);
    };

    const auto timeout = joinWith(408, R"({"success":false,"message":"No opponent."})");
    check(!timeout.has_value(), "a 408 fails the join");
    check(timeout.error().code == kf::ErrorCode::Timeout, "a 408 is a timeout");

    const auto conflict = joinWith(409, R"({"success":false,"message":"You are already in match 1."})");
    check(!conflict.has_value(), "a 409 fails the join");
    check(conflict.error().code == kf::ErrorCode::Conflict, "a 409 is a conflict");

    const auto forbidden = joinWith(403, R"({"success":false,"message":"The token does not match."})");
    check(!forbidden.has_value(), "a 403 fails the join");
    check(forbidden.error().code == kf::ErrorCode::Unauthorised, "a 403 is unauthorised");
}

void test_status_reads_the_queue() {
    auto http = std::make_shared<kf::test::FakeHttpClient>();
    http->responder = [](const std::string&, const std::string&, const std::string&) {
        return kf::http::HttpResponse{
            200,
            R"({"waitingCount":2,"queue":["bot","foe"],"players":[{"name":"bot","isReady":true,"status":"Ready","lastActive":"2026-11-27T10:00:00Z","readySince":"2026-11-27T10:00:00Z","avatarUrl":"/api/challenger/1/avatar","matchId":null,"opponent":null}]})"};
    };

    kf::LobbyClient client(kf::Config{}, http);
    const auto status = client.status();

    check(status.has_value(), "the status is read");
    check(status && status->waitingCount == 2, "the waiting count");
    check(status && status->queue.size() == 2, "the queue");
    check(status && status->queue[0] == "bot", "the first of the queue");
    check(status && status->players.size() == 1, "the players");
    check(status && status->players[0].name == "bot", "the name of the player");
    check(status && status->players[0].isReady, "the player is ready");
    check(http->calls[0].url == "http://localhost:5000/api/lobby/status", "the status URL");
}

int main() {
    test_join_posts_the_ready_request();
    test_unready_posts_the_flag();
    test_join_maps_the_statuses();
    test_status_reads_the_queue();

    if (failures > 0) {
        std::cerr << failures << " check(s) failed.\n";
        return 1;
    }
    std::cout << "All checks passed.\n";
    return 0;
}
