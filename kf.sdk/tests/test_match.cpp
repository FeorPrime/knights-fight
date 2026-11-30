// The match client: the state endpoint, the endpoint templates and the
// frames of the stream.

#include "kf/sdk/MatchClient.hpp"
#include "kf/sdk/MatchStream.hpp"
#include "tests/support/FakeHttpClient.hpp"

#include <chrono>
#include <iostream>
#include <memory>
#include <string>
#include <thread>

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

    const char* STATE = R"({
        "matchId": "1", "status": "InProgress", "winner": "", "turnNumber": 3,
        "boundsMin": {"x": 0, "y": 0}, "boundsMax": {"x": 19, "y": 19},
        "fighter1": {"id": "a", "name": "bot", "position": {"x": 1, "y": 2}, "direction": "North",
                     "hitPoints": 3, "maxHitPoints": 3, "isAlive": true, "isShieldActive": false,
                     "mainWeapon": "Sword", "offhandItem": "Shield", "activeBonuses": [],
                     "bufferedMovesCount": 0},
        "fighter2": {"id": "b", "name": "foe", "position": {"x": 5, "y": 6}, "direction": "South",
                     "hitPoints": 2, "maxHitPoints": 3, "isAlive": true, "isShieldActive": true,
                     "mainWeapon": "Spear", "offhandItem": "Hammer", "activeBonuses": ["Horse"],
                     "bufferedMovesCount": 1},
        "bonuses": [{"id": "c", "type": "Heart", "position": {"x": 3, "y": 3},
                     "hitPoints": 1, "isCollected": false, "isDestroyed": false}]
    })";

} // namespace

void test_get_state_reads_the_state() {
    auto http = std::make_shared<kf::test::FakeHttpClient>();
    http->responder = [](const std::string&, const std::string&, const std::string&) {
        return kf::http::HttpResponse{200, STATE};
    };

    kf::MatchClient client(kf::Config{}, http);
    const auto state = client.getState("1");

    check(state.has_value(), "the state is read");
    check(state && state->matchId == "1", "the match id");
    check(state && state->turnNumber == 3, "the turn number");
    check(state && state->fighter1.name == "bot", "the first fighter");
    check(state && state->fighter2.hitPoints == 2, "the hit points");
    check(state && state->bonuses.size() == 1, "the bonuses");
    check(state && state->bonuses[0].type == "Heart", "the bonus type");
    check(http->calls[0].url == "http://localhost:5000/api/match/1/state", "the state URL");
}

void test_get_state_reports_a_missing_match() {
    auto http = std::make_shared<kf::test::FakeHttpClient>();
    http->responder = [](const std::string&, const std::string&, const std::string&) {
        return kf::http::HttpResponse{404, R"({"message":"no such match"})"};
    };

    kf::MatchClient client(kf::Config{}, http);
    const auto state = client.getState("nope");

    check(!state.has_value(), "a 404 fails");
    check(state.error().code == kf::ErrorCode::NotFound, "a 404 is NotFound");
}

void test_open_stream_uses_the_match_template() {
    auto http = std::make_shared<kf::test::FakeHttpClient>();

    std::string openedUrl;
    kf::MatchClient client(kf::Config{}, http);
    const auto stream = client.openStream("abc", [&openedUrl](const std::string& url) {
        openedUrl = url;
        return std::unique_ptr<kf::http::IEventStream>{};
    });

    // The factory runs on the stream's own thread.
    for (int i = 0; i < 200 && openedUrl.empty(); ++i) {
        std::this_thread::sleep_for(std::chrono::milliseconds(10));
    }

    check(stream.has_value(), "the stream opens");
    check(openedUrl == "http://localhost:5000/api/match/abc/stream", "the stream URL");
}

int main() {
    test_get_state_reads_the_state();
    test_get_state_reports_a_missing_match();
    test_open_stream_uses_the_match_template();

    if (failures > 0) {
        std::cerr << failures << " check(s) failed.\n";
        return 1;
    }
    std::cout << "All checks passed.\n";
    return 0;
}
