// The UDP client the tests use instead of the network. It records what was
// sent and answers with a fixed size.

#ifndef KF_SDK_TESTS_FAKEUDPCLIENT_HPP
#define KF_SDK_TESTS_FAKEUDPCLIENT_HPP

#include "kf/sdk/udp/IUdpClient.hpp"

#include <string>
#include <string_view>
#include <vector>

namespace kf::test {

    class FakeUdpClient final : public udp::IUdpClient {
    public:
        struct Sent {
            std::string host;
            int port{};
            std::string message;
        };

        std::vector<Sent> sent;
        /// The size the send reports. Zero means a failure.
        std::size_t reportedSize{0};
        bool fail{false};

        [[nodiscard]] auto send(const std::string& host, int port,
                                std::span<const std::byte> data) -> Result<size_t> override {
            return send(host, port, std::string_view{reinterpret_cast<const char*>(data.data()),
                                                      data.size()});
        }

        [[nodiscard]] auto send(const std::string& host, int port,
                                std::string_view message) -> Result<size_t> override {
            sent.push_back({.host = host, .port = port, .message = std::string{message}});
            if (fail) {
                return std::unexpected(makeError(ErrorCode::Transport,
                                                 "the socket refused the packet"));
            }
            return reportedSize;
        }
    };

} // namespace kf::test

#endif // KF_SDK_TESTS_FAKEUDPCLIENT_HPP
