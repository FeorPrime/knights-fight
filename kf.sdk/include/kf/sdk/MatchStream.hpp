// The stream of a match: the frames the API publishes, as they arrive.
//
// Two ways to consume it, one implementation. A worker thread reads the
// Server-Sent Events connection and pushes the parsed frames into a bounded
// queue; the poll drains the queue, the callback is called on the worker's
// thread.

#ifndef KF_SDK_MATCHSTREAM_HPP
#define KF_SDK_MATCHSTREAM_HPP

#include "kf/sdk/Error.hpp"
#include "kf/sdk/Models.hpp"
#include "kf/sdk/http/IEventStream.hpp"

#include <chrono>
#include <condition_variable>
#include <cstddef>
#include <deque>
#include <functional>
#include <memory>
#include <mutex>
#include <optional>
#include <string>
#include <thread>
#include <vector>

namespace kf {

    namespace http {
        class IEventStream;
    }

    class MatchStream {
    public:
        /// Builds the event stream of a URL. The factory is the seam: the
        /// default one talks to the network, a test pushes its own frames.
        using EventStreamFactory =
            std::function<std::unique_ptr<http::IEventStream>(const std::string& url)>;

        /// The frames the stream hands over.
        using FrameHandler = std::function<void(const MatchEventFrame&)>;

        /// Called once when the stream ends: the error when it ended badly, an
        /// empty optional when it ran to its end.
        using FinishHandler = std::function<void(const std::optional<Error>&)>;

        /// How many frames the queue holds before the oldest ones are dropped.
        static constexpr std::size_t QueueCapacity = 256;

        MatchStream(std::string url, EventStreamFactory factory);
        ~MatchStream();

        MatchStream(const MatchStream&) = delete;
        MatchStream& operator=(const MatchStream&) = delete;

        /// Waits up to `timeout` for the next frame.
        ///
        /// An empty optional means the wait expired and nothing arrived. An
        /// error means the stream ended badly: the message says why, the way
        /// the client has always reported it.
        Result<std::optional<MatchEventFrame>> poll(std::chrono::milliseconds timeout);

        /// Registers a handler that receives every frame. It runs on the
        /// stream's own thread and must not block for long. Registering a
        /// handler and polling at the same time is allowed - both drain the
        /// same queue.
        void onFrame(FrameHandler handler);

        /// Registers a handler for the end of the stream. It runs on the
        /// stream's own thread - or at once, on the caller's thread, when the
        /// stream has already ended.
        void onFinish(FinishHandler handler);

        /// Whether the stream has ended - cleanly or with an error. The error
        /// itself is reported by poll.
        [[nodiscard]] auto finished() const -> bool;

        /// Stops the stream. The destructor does it too. A stream that is
        /// blocked on the network may take until the transfer ends to stop.
        void close();

    private:
        void start();
        void stop();
        void push(MatchEventFrame frame);
        void finish(std::optional<Error> error);

        std::string _url;
        EventStreamFactory _factory;

        mutable std::mutex _mutex;
        std::condition_variable _ready;
        std::deque<MatchEventFrame> _queue;
        std::vector<FrameHandler> _handlers;
        std::vector<FinishHandler> _finishHandlers;
        bool _running{false};
        bool _finished{false};
        std::optional<Error> _error;
        std::thread _worker;
    };

} // namespace kf

#endif // KF_SDK_MATCHSTREAM_HPP
