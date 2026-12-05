// The game commands: the packets the UDP protocol carries.

#ifndef KF_SDK_COMMANDCLIENT_HPP
#define KF_SDK_COMMANDCLIENT_HPP

#include "kf/sdk/Config.hpp"
#include "kf/sdk/Enums.hpp"
#include "kf/sdk/Error.hpp"
#include "kf/sdk/UdpPacket.hpp"

#include <cstdint>
#include <memory>
#include <optional>
#include <string>
#include <utility>

namespace kf {

    namespace udp {
        class IUdpClient;
    }

    class CommandClient {
    public:
        CommandClient(Config config, std::shared_ptr<udp::IUdpClient> udp);

        /// Builds the packet of one command. The OTP seed may be a Base32 seed
        /// or a six-digit code; a seed is turned into the code of the moment.
        Result<UdpPacket> createPacket(const std::string& challengerName,
                                       const std::string& otpSeedOrCode,
                                       Command command,
                                       uint32_t sequenceNumber = 1,
                                       std::optional<int64_t> timestampMs = std::nullopt);

        /// Sends a prepared packet to the configured host and port.
        Result<size_t> send(const UdpPacket& packet);

        /// Sends a prepared packet to an explicit host and port.
        Result<size_t> sendTo(const UdpPacket& packet, const std::string& host, int port);

        /// Builds and sends one command.
        Result<size_t> sendCommand(const std::string& challengerName,
                                   const std::string& otpSeedOrCode,
                                   Command command,
                                   uint32_t sequenceNumber = 1);
        void setUdpHost(std::string host) { _config.udpHost = std::move(host); }

    private:
        Config _config;
        std::shared_ptr<udp::IUdpClient> _udp;
    };

} // namespace kf

#endif // KF_SDK_COMMANDCLIENT_HPP
