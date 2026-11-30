// The match stream: the frames that arrive, the poll that waits for them,
// the callback that receives them and the end of the stream.

#include "kf/sdk/MatchStream.hpp"
#include "tests/support/FakeEventStream.hpp"

#include <atomic>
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

    const char* FRAME = R"({"matchId":"1","kind":"turn","turnNumber":7,"events":[],"state":{
        "matchId":"1","status":"InProgress","winner":"","turnNumber":7,
        "boundsMin":{"x":0,"y":0},"boundsMax":{"x":19,"y":19},
        "fighter1":{"id":"a","name":"bot","position":{"x":1,"y":2},"direction":"North",
                    "hitPoints":3,"maxHitPoints":3,"isAlive":true,"isShieldActive":false,
                    "mainWeapon":"Sword","offhandItem":"Shield","activeBonuses":[],
                    "bufferedMovesCount":0},
        "fighter2":{"id":"b","name":"foe","position":{"x":5,"y":6},"direction":"South",
                    "hitPoints":3,"maxHitPoints":3,"isAlive":true,"isShieldActive":false,
                    "mainWeapon":"Spear","offhandItem":"Hammer","activeBonuses":["Horse"],
                    "bufferedMovesCount":0},
        "bonuses":[]}})";

} // namespace

void test_poll_returns_the_frame() {
    auto fake = std::make_shared<kf::test::FakeEventStream>();
    fake->frames = {FRAME};

    kf::MatchStream stream("http://localhost:5000/api/match/1/stream",
                           [fake](const std::string&) -> std::unique_ptr<kf::http::IEventStream> {
                               return std::make_unique<kf::test::SharedEventStream>(fake);
                           });

    fake->release();
    const auto frame = stream.poll(std::chrono::seconds(2));
    check(frame.has_value(), "the poll succeeds");
    check(frame && frame->has_value(), "a frame arrived");
    check(frame && frame->has_value() && (*frame)->turnNumber == 7, "the turn number");
    check(frame && frame->has_value() && (*frame)->state.fighter1.name == "bot", "the fighter");
    check(frame && frame->has_value() && (*frame)->state.fighter2.activeBonuses.size() == 1,
          "the bonuses");
}

void test_poll_times_out() {
    auto fake = std::make_shared<kf::test::FakeEventStream>();

    kf::MatchStream stream("http://localhost:5000/api/match/1/stream",
                           [fake](const std::string&) -> std::unique_ptr<kf::http::IEventStream> {
                               return std::make_unique<kf::test::SharedEventStream>(fake);
                           });

    const auto frame = stream.poll(std::chrono::milliseconds(50));
    check(frame.has_value(), "the poll succeeds");
    check(frame && !frame->has_value(), "no frame arrived");
    fake->release();
}

void test_the_callback_receives_the_frames() {
    auto fake = std::make_shared<kf::test::FakeEventStream>();
    fake->frames = {FRAME};

    kf::MatchStream stream("http://localhost:5000/api/match/1/stream",
                           [fake](const std::string&) -> std::unique_ptr<kf::http::IEventStream> {
                               return std::make_unique<kf::test::SharedEventStream>(fake);
                           });

    std::atomic<int> received{0};
    stream.onFrame([&received](const kf::MatchEventFrame&) { received++; });
    fake->release();

    for (int i = 0; i < 200 && received == 0; ++i) {
        std::this_thread::sleep_for(std::chrono::milliseconds(10));
    }
    check(received.load() == 1, "the callback received the frame");
}

void test_the_stream_reports_its_end() {
    auto fake = std::make_shared<kf::test::FakeEventStream>();
    fake->frames = {FRAME};
    fake->transportError = "the connection was reset";

    kf::MatchStream stream("http://localhost:5000/api/match/1/stream",
                           [fake](const std::string&) -> std::unique_ptr<kf::http::IEventStream> {
                               return std::make_unique<kf::test::SharedEventStream>(fake);
                           });

    fake->release();
    const auto frame = stream.poll(std::chrono::seconds(2));
    check(frame.has_value(), "the first frame arrives");
    check(frame && frame->has_value(), "the first frame is there");

    const auto next = stream.poll(std::chrono::seconds(2));
    check(!next.has_value(), "the end of the stream is an error");
    check(next.error().code == kf::ErrorCode::Transport, "the end is a transport error");
    check(next.error().message.find("the connection was reset") != std::string::npos,
          "the message carries the reason");
    check(stream.finished(), "the stream reports that it finished");
}

void test_the_finish_handler_learns_the_end() {
    auto fake = std::make_shared<kf::test::FakeEventStream>();
    fake->transportError = "the connection was reset";

    kf::MatchStream stream("http://localhost:5000/api/match/1/stream",
                           [fake](const std::string&) -> std::unique_ptr<kf::http::IEventStream> {
                               return std::make_unique<kf::test::SharedEventStream>(fake);
                           });

    std::atomic<int> calls{0};
    std::atomic<bool> sawError{false};
    stream.onFinish([&](const std::optional<kf::Error>& failure) {
        calls++;
        sawError = failure.has_value() && failure->code == kf::ErrorCode::Transport;
    });
    fake->release();

    for (int i = 0; i < 200 && calls == 0; ++i) {
        std::this_thread::sleep_for(std::chrono::milliseconds(10));
    }
    check(calls.load() == 1, "the finish handler ran once");
    check(sawError.load(), "the finish handler received the transport error");

    // A handler registered after the end learns it at once.
    std::atomic<int> late{0};
    stream.onFinish([&](const std::optional<kf::Error>&) { late++; });
    check(late.load() == 1, "a late finish handler runs at once");
}

int main() {
    test_poll_returns_the_frame();
    test_poll_times_out();
    test_the_callback_receives_the_frames();
    test_the_stream_reports_its_end();
    test_the_finish_handler_learns_the_end();

    if (failures > 0) {
        std::cerr << failures << " check(s) failed.\n";
        return 1;
    }
    std::cout << "All checks passed.\n";
    return 0;
}
