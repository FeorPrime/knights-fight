#include "kf/sdk/http/SseFrameParser.hpp"

namespace kf::http {

    namespace {

        /// The payload of one frame: the "data:" lines, joined with newlines.
        std::string payloadOf(std::string_view block) {
            std::string data;
            std::size_t start = 0;

            while (start <= block.size()) {
                auto end = block.find('\n', start);
                const auto line = block.substr(start, end == std::string_view::npos
                    ? std::string_view::npos : end - start);

                if (line.starts_with("data:")) {
                    auto value = line.substr(5);
                    if (!value.empty() && value.front() == ' ') {
                        value.remove_prefix(1);
                    }
                    if (!data.empty()) data += '\n';
                    data.append(value);
                }

                if (end == std::string_view::npos) break;
                start = end + 1;
            }

            return data;
        }

    }

    std::vector<std::string> SseFrameParser::feed(std::string_view chunk) {
        _buffer.append(chunk);

        std::vector<std::string> frames;
        while (true) {
            const auto end = _buffer.find("\n\n");
            if (end == std::string::npos) break;

            // The block is read before the buffer is trimmed - erasing it first
            // would shift the bytes the view points at.
            auto payload = payloadOf(std::string_view(_buffer).substr(0, end));
            _buffer.erase(0, end + 2);

            if (!payload.empty()) {
                frames.push_back(std::move(payload));
            }
        }

        return frames;
    }

} // namespace kf::http
