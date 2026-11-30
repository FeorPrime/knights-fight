// The UDP transport of the game commands.
//
// The interface is the seam: the command client sends through it, so a test
// can record the packets without opening a socket.

#ifndef KF_SDK_UDP_IUDPCLIENT_HPP
#define KF_SDK_UDP_IUDPCLIENT_HPP

#include "kf/sdk/Error.hpp"

#include <cstddef>
#include <span>
#include <string>
#include <string_view>

namespace kf::udp {

    class IUdpClient {
    public:
        virtual ~IUdpClient() = default;

        [[nodiscard]] virtual auto send(const std::string& host, int port,
                                        std::span<const std::byte> data) -> Result<size_t> = 0;

        [[nodiscard]] virtual auto send(const std::string& host, int port,
                                        std::string_view message) -> Result<size_t> = 0;
    };

} // namespace kf::udp

#endif // KF_SDK_UDP_IUDPCLIENT_HPP
