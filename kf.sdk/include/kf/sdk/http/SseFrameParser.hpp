// The reader for the Server-Sent Events stream the API serves. The stream
// arrives in chunks that cut wherever the network likes, so the parser keeps
// the unfinished tail of the last chunk until the rest of the frame arrives.

#ifndef KF_SDK_HTTP_SSEFRAMEPARSER_HPP
#define KF_SDK_HTTP_SSEFRAMEPARSER_HPP

#include <string>
#include <string_view>
#include <vector>

namespace kf::http {

    /// Splits a Server-Sent Events byte stream into the payloads of its frames.
    /// A pure function of the bytes it is fed - the state is only the incomplete
    /// tail of the last chunk.
    class SseFrameParser {
    public:
        /// Feeds a chunk and returns the frames it completed.
        std::vector<std::string> feed(std::string_view chunk);

    private:
        std::string _buffer;
    };

} // namespace kf::http

#endif // KF_SDK_HTTP_SSEFRAMEPARSER_HPP
