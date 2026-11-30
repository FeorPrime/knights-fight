#ifndef KF_SDK_UDP_UDPCLIENT_HPP
#define KF_SDK_UDP_UDPCLIENT_HPP

#include "kf/sdk/udp/IUdpClient.hpp"

namespace kf::udp {

    class UdpClient final : public IUdpClient {
    public:
        UdpClient();
        ~UdpClient() override;

        [[nodiscard]] auto send(const std::string& host, int port,
                                std::span<const std::byte> data) -> Result<size_t> override;

        [[nodiscard]] auto send(const std::string& host, int port,
                                std::string_view message) -> Result<size_t> override;
    };

} // namespace kf::udp

#endif // KF_SDK_UDP_UDPCLIENT_HPP
