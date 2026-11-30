// The event stream the tests use instead of the network. The frames are held
// until the test releases them, so the stream cannot end before the test has
// registered its callback.

#ifndef KF_SDK_TESTS_FAKEEVENTSTREAM_HPP
#define KF_SDK_TESTS_FAKEEVENTSTREAM_HPP

#include "kf/sdk/http/IEventStream.hpp"

#include <chrono>
#include <condition_variable>
#include <mutex>
#include <string>
#include <string_view>
#include <vector>

namespace kf::test {

    class FakeEventStream final : public http::IEventStream {
    public:
        /// The frames the stream hands over when it runs.
        std::vector<std::string> frames;
        /// What the stream reports when it ends. 200 means it ran to the end.
        int status{200};
        /// The transport error the stream reports, if any.
        std::string transportError;

        void release() {
            {
                std::lock_guard lock(mutex);
                released = true;
            }
            cv.notify_all();
        }

        [[nodiscard]] auto run(const FrameHandler& onFrame) -> http::SseOutcome override {
            {
                std::unique_lock lock(mutex);
                cv.wait_for(lock, std::chrono::seconds(5), [this] { return released; });
            }

            for (const auto& frame : frames) {
                onFrame(frame);
            }

            if (!transportError.empty()) {
                return std::unexpected(transportError);
            }
            return status;
        }

    private:
        std::mutex mutex;
        std::condition_variable cv;
        bool released{false};
    };

    /// The stream the MatchStream factory hands over: the test keeps its own
    /// reference to the fake, so it can release the frames after the callback
    /// is registered.
    class SharedEventStream final : public http::IEventStream {
    public:
        explicit SharedEventStream(std::shared_ptr<FakeEventStream> fake)
            : _fake(std::move(fake)) {}

        [[nodiscard]] auto run(const FrameHandler& onFrame) -> http::SseOutcome override {
            return _fake->run(onFrame);
        }

    private:
        std::shared_ptr<FakeEventStream> _fake;
    };

} // namespace kf::test

#endif // KF_SDK_TESTS_FAKEEVENTSTREAM_HPP
