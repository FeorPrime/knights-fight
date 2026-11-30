#include "kf/sdk/MatchStream.hpp"

#include "kf/sdk/http/CprEventStream.hpp"
#include "kf/sdk/http/IEventStream.hpp"
#include "kf/sdk/http/SseOutcome.hpp"

#include <exception>
#include <format>
#include <utility>

namespace kf {

    namespace {
        /// A frame that does not parse is skipped: it must not kill the stream,
        /// and the state is still reachable through the state endpoint.
        auto parseFrame(const std::string& json) -> std::optional<MatchEventFrame> {
            const auto parsed = parseMatchEventFrameText(json);
            if (!parsed) {
                return std::nullopt;
            }
            return *parsed;
        }
    } // namespace

    MatchStream::MatchStream(std::string url, EventStreamFactory factory)
        : _url(std::move(url)), _factory(std::move(factory))
    {
        if (!_factory) {
            _factory = [](const std::string& url) {
                return std::make_unique<http::CprEventStream>(url);
            };
        }
        start();
    }

    MatchStream::~MatchStream() {
        stop();
    }

    void MatchStream::start() {
        {
            std::lock_guard lock(_mutex);
            _running = true;
        }

        _worker = std::thread([this] {
            auto stream = _factory(_url);
            if (!stream) {
                finish(makeError(ErrorCode::Transport,
                                 "The event stream could not be created."));
                return;
            }

            const auto outcome = stream->run([this](std::string_view frame) {
                if (const auto parsed = parseFrame(std::string{frame})) {
                    push(*parsed);
                }
            });

            std::optional<Error> error;
            if (!outcome) {
                error = makeError(ErrorCode::Transport, outcome.error());
            } else if (*outcome != 200) {
                const auto message = http::describeStreamOutcome(outcome);
                error = makeError(errorCodeForStatus(*outcome),
                                  message.empty()
                                      ? std::format("The event stream ended with HTTP {}.",
                                                    *outcome)
                                      : message,
                                  *outcome);
            }
            finish(std::move(error));
        });
    }

    void MatchStream::finish(std::optional<Error> error) {
        std::vector<FinishHandler> handlers;
        {
            std::lock_guard lock(_mutex);
            _error = std::move(error);
            _finished = true;
            _running = false;
            handlers = _finishHandlers;
        }
        _ready.notify_all();

        for (const auto& handler : handlers) {
            handler(_error);
        }
    }

    void MatchStream::stop() {
        {
            std::lock_guard lock(_mutex);
            _running = false;
        }
        _ready.notify_all();
        // The worker may already have finished on its own - _running is false
        // then - but the thread is still joinable, and a joinable std::thread
        // that is destroyed calls std::terminate. Join it either way.
        if (_worker.joinable()) {
            _worker.join();
        }
    }

    void MatchStream::push(MatchEventFrame frame) {
        std::vector<FrameHandler> handlers;
        {
            std::lock_guard lock(_mutex);
            if (_queue.size() >= QueueCapacity) {
                _queue.pop_front();
            }
            _queue.push_back(frame);
            handlers = _handlers;
        }
        _ready.notify_all();

        for (const auto& handler : handlers) {
            handler(frame);
        }
    }

    auto MatchStream::poll(std::chrono::milliseconds timeout)
        -> Result<std::optional<MatchEventFrame>> {
        std::unique_lock lock(_mutex);
        _ready.wait_for(lock, timeout, [this] { return !_queue.empty() || _finished; });

        if (!_queue.empty()) {
            auto frame = std::move(_queue.front());
            _queue.pop_front();
            return std::optional<MatchEventFrame>{std::move(frame)};
        }

        if (_error) {
            return std::unexpected(*_error);
        }

        return std::optional<MatchEventFrame>{std::nullopt};
    }

    void MatchStream::onFrame(FrameHandler handler) {
        std::lock_guard lock(_mutex);
        _handlers.push_back(std::move(handler));
    }

    void MatchStream::onFinish(FinishHandler handler) {
        std::optional<Error> error;
        {
            std::lock_guard lock(_mutex);
            if (!_finished) {
                _finishHandlers.push_back(std::move(handler));
                return;
            }
            error = _error;
        }
        // The stream already ended: the handler learns it at once.
        handler(error);
    }

    auto MatchStream::finished() const -> bool {
        std::lock_guard lock(_mutex);
        return _finished;
    }

    void MatchStream::close() {
        stop();
    }

} // namespace kf
