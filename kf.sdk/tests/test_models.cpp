// The SDK's mirror of the API's match JSON: the field names, the nulls the
// API sends, and the error a frame with missing fields has to raise.

#include "kf/sdk/Models.hpp"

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

    // A frame shaped exactly like the API's: camelCase, nulls where the API sends
    // them, a Guid as a string. The raw string needs its own delimiter - the
    // payload contains the sequence )" inside a description.
    const char* FRAME = R"JSON({
        "matchId": "11111111-2222-3333-4444-555555555555",
        "kind": "turn",
        "turnNumber": 42,
        "events": [
            {
                "eventType": "Moved",
                "description": "Alice moved to (2, 1)",
                "subjectId": "Alice",
                "position": { "x": 2, "y": 1 },
                "value": 1
            },
            {
                "eventType": "BonusCollected",
                "description": "Bob collected a Heart",
                "subjectId": null,
                "position": null,
                "value": null
            }
        ],
        "state": {
            "matchId": "11111111-2222-3333-4444-555555555555",
            "status": "InProgress",
            "winner": "None",
            "turnNumber": 42,
            "boundsMin": { "x": 0, "y": 0 },
            "boundsMax": { "x": 19, "y": 19 },
            "fighter1": {
                "id": "Alice",
                "name": "Alice",
                "position": { "x": 2, "y": 1 },
                "direction": "East",
                "hitPoints": 2,
                "maxHitPoints": 3,
                "isAlive": true,
                "isShieldActive": false,
                "mainWeapon": "Sword",
                "offhandItem": "Shield",
                "activeBonuses": ["Heart"],
                "bufferedMovesCount": 1
            },
            "fighter2": {
                "id": "Bob",
                "name": "Bob",
                "position": { "x": 18, "y": 18 },
                "direction": "West",
                "hitPoints": 3,
                "maxHitPoints": 3,
                "isAlive": true,
                "isShieldActive": true,
                "mainWeapon": "Spear",
                "offhandItem": "Hammer",
                "activeBonuses": [],
                "bufferedMovesCount": 0
            },
            "bonuses": [
                {
                    "id": "99999999-8888-7777-6666-555555555555",
                    "type": "Heart",
                    "position": { "x": 5, "y": 14 },
                    "hitPoints": 1,
                    "isCollected": false,
                    "isDestroyed": false
                }
            ]
        }
    })JSON";

}

int main() {
    const auto json = nlohmann::json::parse(FRAME);
    const auto frame = json.get<kf::MatchEventFrame>();

    check(frame.matchId == "11111111-2222-3333-4444-555555555555", "the frame carries the match id");
    check(frame.kind == "turn", "the frame carries the kind");
    check(frame.turnNumber == 42, "the frame carries the turn number");

    check(frame.events.size() == 2, "the frame carries both events");
    check(frame.events[0].eventType == "Moved", "the event carries its type");
    check(frame.events[0].description == "Alice moved to (2, 1)", "the event carries its description");
    check(frame.events[0].subjectId == "Alice", "the event carries its subject");
    check(frame.events[0].hasPosition && frame.events[0].position.x == 2, "the event carries its position");
    check(frame.events[0].hasValue && frame.events[0].value == 1, "the event carries its value");

    // The API sends null for the fields an event does not carry.
    check(frame.events[1].subjectId.empty(), "a null subject reads as empty");
    check(!frame.events[1].hasPosition, "a null position is not a position");
    check(!frame.events[1].hasValue, "a null value is not a value");

    check(frame.state.fighter1.name == "Alice", "the state carries the first fighter");
    check(frame.state.fighter1.activeBonuses.size() == 1, "the active bonuses are a list of strings");
    check(frame.state.fighter1.activeBonuses[0] == "Heart", "the first bonus is a Heart");
    check(frame.state.fighter1.hitPoints == 2, "the fighter carries its hit points");
    check(frame.state.bonuses.size() == 1, "the state carries the bonuses");
    check(frame.state.bonuses[0].type == "Heart", "the bonus carries its type");
    check(frame.state.boundsMax.x == 19, "the state carries the bounds");

    // A field that is not there at all is an error the caller has to handle.
    // The best-effort path does not throw: the target keeps its defaults.
    bool threw = false;
    kf::MatchEventFrame bestEffort;
    try {
        bestEffort = nlohmann::json::parse(R"({"matchId": "x"})").get<kf::MatchEventFrame>();
    } catch (const std::exception&) {
        threw = true;
    }
    check(!threw, "a frame without its fields does not throw");
    check(bestEffort.matchId.empty(), "the best-effort path leaves the frame at its defaults");
    check(bestEffort.kind.empty(), "the best-effort path leaves the kind at its defaults");
    check(bestEffort.events.empty(), "the best-effort path leaves the events empty");

    // The safe entry points: the same payload, parsed without an exception
    // crossing the SDK's boundary.
    const auto parsedFrame = kf::parseMatchEventFrame(json);
    check(parsedFrame.has_value(), "the frame is parsed into a result");
    if (parsedFrame) {
        check(parsedFrame->matchId == frame.matchId, "the parsed frame carries the match id");
        check(parsedFrame->kind == "turn", "the parsed frame carries the kind");
        check(parsedFrame->turnNumber == 42, "the parsed frame carries the turn number");
        check(parsedFrame->events.size() == 2, "the parsed frame carries both events");
        check(parsedFrame->events[0].eventType == "Moved", "the parsed event carries its type");
        check(parsedFrame->events[0].hasPosition, "the parsed event carries its position");
        check(parsedFrame->events[1].subjectId.empty(), "a null subject reads as empty");
        check(!parsedFrame->events[1].hasPosition, "a null position is not a position");
        check(!parsedFrame->events[1].hasValue, "a null value is not a value");
        check(parsedFrame->state.fighter1.name == "Alice", "the parsed frame carries the first fighter");
    }

    const auto parsedState = kf::parseMatchState(json.at("state"));
    check(parsedState.has_value(), "the state is parsed into a result");
    if (parsedState) {
        check(parsedState->fighter1.name == "Alice", "the parsed state carries the first fighter");
        check(parsedState->fighter1.hitPoints == 2, "the parsed state carries the hit points");
        check(parsedState->boundsMax.x == 19, "the parsed state carries the bounds");
        check(parsedState->bonuses.size() == 1, "the parsed state carries the bonuses");
    }

    // A payload that does not match the shape is a protocol error, not a throw.
    const auto brokenFrame = kf::parseMatchEventFrame(nlohmann::json::parse(R"({"matchId": "x"})"));
    check(!brokenFrame.has_value(), "a frame without its fields is refused");
    if (!brokenFrame) {
        check(brokenFrame.error().code == kf::ErrorCode::Protocol,
              "the refused frame carries the protocol error code");
        check(!brokenFrame.error().message.empty(), "the refused frame carries a message");
        check(brokenFrame.error().message.find("kind") != std::string::npos,
              "the refused frame names the field it misses");
    }

    const auto brokenState = kf::parseMatchState(nlohmann::json::parse(R"({"matchId": "x"})"));
    check(!brokenState.has_value(), "a state without its fields is refused");
    if (!brokenState) {
        check(brokenState.error().code == kf::ErrorCode::Protocol,
              "the refused state carries the protocol error code");
        check(brokenState.error().message.find("status") != std::string::npos,
              "the refused state names the field it misses");
    }

    // A field that is missing inside a fighter is a protocol error too, and
    // not a fighter that silently keeps its defaults.
    auto withoutHitPoints = json.at("state");
    withoutHitPoints["fighter1"].erase("hitPoints");
    const auto brokenFighter = kf::parseMatchState(withoutHitPoints);
    check(!brokenFighter.has_value(), "a fighter without its hit points is refused");
    if (!brokenFighter) {
        check(brokenFighter.error().code == kf::ErrorCode::Protocol,
              "the refused fighter carries the protocol error code");
        check(brokenFighter.error().message.find("hitPoints") != std::string::npos,
              "the refused fighter names the field it misses");
    }

    // A field of the wrong type is a protocol error as well.
    auto withWrongType = json.at("state");
    withWrongType["turnNumber"] = "forty two";
    const auto wrongType = kf::parseMatchState(withWrongType);
    check(!wrongType.has_value(), "a state with a turn number of the wrong type is refused");
    if (!wrongType) {
        check(wrongType.error().code == kf::ErrorCode::Protocol,
              "the wrong type carries the protocol error code");
    }

    // The text variants: the body arrives as text, so the SDK owns the syntax
    // error as well.
    const auto textState = kf::parseMatchStateText(json.at("state").dump());
    check(textState.has_value(), "the state is parsed from its text");
    if (textState) {
        check(textState->fighter1.name == "Alice", "the state parsed from its text carries the fighter");
    }

    const auto brokenText = kf::parseMatchStateText("{ not json");
    check(!brokenText.has_value(), "a body that is not JSON is refused");
    if (!brokenText) {
        check(brokenText.error().code == kf::ErrorCode::Protocol,
              "the refused body carries the protocol error code");
        check(brokenText.error().message.find("JSON") != std::string::npos,
              "the refused body says it is not JSON");
    }

    const auto frameText = kf::parseMatchEventFrameText(json.dump());
    check(frameText.has_value(), "the frame is parsed from its text");
    if (frameText) {
        check(frameText->matchId == "11111111-2222-3333-4444-555555555555",
              "the frame parsed from its text carries the match id");
    }

    const auto brokenFrameText = kf::parseMatchEventFrameText("{ not json");
    check(!brokenFrameText.has_value(), "a frame body that is not JSON is refused");
    if (!brokenFrameText) {
        check(brokenFrameText.error().message.find("JSON") != std::string::npos,
              "the refused frame body says it is not JSON");
    }

    if (failures == 0) {
        std::cout << "All model tests passed!\n";
        return 0;
    }
    std::cerr << failures << " model test(s) failed.\n";
    return 1;
}
