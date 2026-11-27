#ifndef KF_SDK_HTTP_CPREVENTSTREAM_HPP
#define KF_SDK_HTTP_CPREVENTSTREAM_HPP

#include "kf/sdk/http/IEventStream.hpp"

#include <string>

namespace kf::http {

    /// The cpr-backed event stream. The URL is the one the API serves the
    /// match's events on.
    class CprEventStream final : public IEventStream {
    public:
        explicit CprEventStream(std::string url);

        [[nodiscard]] auto run(const FrameHandler& handler) -> SseOutcome override;

    private:
        std::string _url;
    };

} // namespace kf::http

#endif // KF_SDK_HTTP_CPREVENTSTREAM_HPP
