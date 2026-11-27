// The match service: the endpoint templates it fills with the match id, the
// state it reads, and the frames it parses.

#include "services/MatchService.h"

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

    // A client that answers with what the test tells it to, and remembers the
    // URL it was asked for.
    class FakeHttpClient : public kf::http::IHttpClient {
    public:
        std::string lastUrl;
        kf::Result<kf::http::HttpResponse> answer{
            kf::http::HttpResponse{200, "{}"}};

        auto get(std::string_view url, std::string_view)
            -> kf::Result<kf::http::HttpResponse> override {
            lastUrl = std::string(url);
            return answer;
        }

        auto post(std::string_view, std::string, std::string_view, std::string_view)
            -> kf::Result<kf::http::HttpResponse> override {
            return answer;
        }

        auto postMultipart(std::string_view, const kf::http::MultipartFile&, std::string_view)
            -> kf::Result<kf::http::HttpResponse> override {
            return answer;
        }
    };

    // The state the API answers with: camelCase, the two fighters and no bonus.
    const char* STATE = R"JSON({
        "matchId": "11111111-2222-3333-4444-555555555555",
        "status": "InProgress",
        "winner": "",
        "turnNumber": 7,
        "boundsMin": { "x": 0, "y": 0 },
        "boundsMax": { "x": 19, "y": 19 },
        "fighter1": {
            "id": "11111111-2222-3333-4444-555555555555",
            "name": "Alice",
            "position": { "x": 3, "y": 4 },
            "direction": "North",
            "hitPoints": 2,
            "maxHitPoints": 3,
            "isAlive": true,
            "isShieldActive": false,
            "mainWeapon": "Sword",
            "offhandItem": "Shield",
            "activeBonuses": [],
            "bufferedMovesCount": 0
        },
        "fighter2": {
            "id": "66666666-7777-8888-9999-000000000000",
            "name": "Bob",
            "position": { "x": 10, "y": 11 },
            "direction": "South",
            "hitPoints": 3,
            "maxHitPoints": 3,
            "isAlive": true,
            "isShieldActive": false,
            "mainWeapon": "Axe",
            "offhandItem": "",
            "activeBonuses": [],
            "bufferedMovesCount": 1
        },
        "bonuses": []
    })JSON";

} // namespace

void test_stream_url() {
    cfg::AppConfig cfg;
    auto http = std::make_shared<FakeHttpClient>();
    services::MatchService matches(http, cfg);

    check(matches.streamUrl("abc") == "http://localhost:5000/api/match/abc/stream",
        "the stream url carries the match id");

    // A base url that is given explicitly moves the endpoint with it.
    cfg::AppConfig moved;
    moved.baseUrl = "https://knightfight.example/api";
    moved.matchStreamUrl = moved.baseUrl + "/match/{id}/stream";
    services::MatchService movedMatches(http, moved);
    check(movedMatches.streamUrl("abc") == "https://knightfight.example/api/match/abc/stream",
        "the stream url follows the configured base url");
}

void test_get_state() {
    cfg::AppConfig cfg;
    auto http = std::make_shared<FakeHttpClient>();
    services::MatchService matches(http, cfg);

    http->answer = kf::http::HttpResponse{200, STATE};
    auto state = matches.getState("11111111-2222-3333-4444-555555555555");
    check(state.has_value(), "the state is read");
    check(state && state->matchId == "11111111-2222-3333-4444-555555555555",
        "the state carries the match id");
    check(state && state->turnNumber == 7, "the state carries the turn number");
    check(state && state->fighter1.name == "Alice", "the state carries the first fighter");
    check(state && state->fighter1.hitPoints == 2, "the state carries the hit points");
    check(state && state->fighter2.name == "Bob", "the state carries the second fighter");
    check(http->lastUrl == "http://localhost:5000/api/match/11111111-2222-3333-4444-555555555555/state",
        "the state is asked for on the singular match route");

    // A match that does not exist is reported, not shown as an empty board.
    http->answer = kf::http::HttpResponse{404, R"({"message":"Match not found."})"};
    auto missing = matches.getState("nope");
    check(!missing.has_value(), "a missing match is an error");
    check(!missing && missing.error().find("404") != std::string::npos,
        "the error carries the HTTP status");

    // A body that is not the state is reported too.
    http->answer = kf::http::HttpResponse{200, "{ not json"};
    auto broken = matches.getState("nope");
    check(!broken.has_value(), "a broken body is an error");

    // The server was not reached at all.
    http->answer = std::unexpected(kf::makeError(kf::ErrorCode::Transport, "cannot connect"));
    auto unreachable = matches.getState("nope");
    check(!unreachable.has_value(), "an unreachable server is an error");
    check(!unreachable && unreachable.error() == "cannot connect",
        "the error of the client is passed on");
}

void test_parse_frame() {
    auto frame = services::MatchService::parseFrame(R"JSON({
        "matchId": "11111111-2222-3333-4444-555555555555",
        "kind": "turn",
        "turnNumber": 8,
        "events": [
            {
                "eventType": "Moved",
                "description": "Alice moved to (2, 1)",
                "subjectId": "Alice",
                "position": { "x": 2, "y": 1 },
                "value": 1
            }
        ],
        "state": {
            "matchId": "11111111-2222-3333-4444-555555555555",
            "status": "InProgress",
            "winner": "",
            "turnNumber": 8,
            "boundsMin": { "x": 0, "y": 0 },
            "boundsMax": { "x": 19, "y": 19 },
            "fighter1": {
                "id": "11111111-2222-3333-4444-555555555555",
                "name": "Alice",
                "position": { "x": 2, "y": 1 },
                "direction": "North",
                "hitPoints": 3,
                "maxHitPoints": 3,
                "isAlive": true,
                "isShieldActive": false,
                "mainWeapon": "Sword",
                "offhandItem": "Shield",
                "activeBonuses": [],
                "bufferedMovesCount": 0
            },
            "fighter2": {
                "id": "66666666-7777-8888-9999-000000000000",
                "name": "Bob",
                "position": { "x": 10, "y": 11 },
                "direction": "South",
                "hitPoints": 3,
                "maxHitPoints": 3,
                "isAlive": true,
                "isShieldActive": false,
                "mainWeapon": "Axe",
                "offhandItem": "",
                "activeBonuses": [],
                "bufferedMovesCount": 1
            },
            "bonuses": []
        }
    })JSON");
    check(frame.has_value(), "the frame is parsed");
    check(frame && frame->kind == "turn", "the frame carries the kind");
    check(frame && frame->turnNumber == 8, "the frame carries the turn number");
    check(frame && frame->events.size() == 1, "the frame carries the event");
    check(frame && frame->events[0].eventType == "Moved", "the event carries its type");
    check(frame && frame->state.fighter1.position.x == 2, "the frame carries the state");

    auto broken = services::MatchService::parseFrame("{ not json");
    check(!broken.has_value(), "a broken frame is an error");
    check(!broken && broken.error().find("JSON") != std::string::npos,
        "the error says the frame is not JSON");

    // A frame without its fields is an error too.
    auto incomplete = services::MatchService::parseFrame(R"({"matchId":"x"})");
    check(!incomplete.has_value(), "a frame without its fields is an error");
}

int main() {
    test_stream_url();
    test_get_state();
    test_parse_frame();

    if (failures == 0) {
        std::cout << "All match service tests passed!\n";
        return 0;
    }
    std::cerr << failures << " match service test(s) failed.\n";
    return 1;
}
