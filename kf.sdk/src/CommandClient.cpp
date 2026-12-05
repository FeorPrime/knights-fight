#include "kf/sdk/CommandClient.hpp"

#include "kf/sdk/crypto/OtpService.h"
#include "kf/sdk/udp/IUdpClient.hpp"

#include <algorithm>
#include <chrono>
#include <format>
#include <utility>

namespace kf {

    namespace {
        auto isSixDigits(std::string_view text) -> bool {
            return text.size() == 6 && std::all_of(text.begin(), text.end(), [](char c) {
                return c >= '0' && c <= '9';
            });
        }
    } // namespace

    CommandClient::CommandClient(Config config, std::shared_ptr<udp::IUdpClient> udp)
        : _config(std::move(config)), _udp(std::move(udp))
    {
    }

    auto CommandClient::createPacket(const std::string& challengerName,
                                     const std::string& otpSeedOrCode,
                                     Command command,
                                     uint32_t sequenceNumber,
                                     std::optional<int64_t> timestampMs) -> Result<UdpPacket> {
        if (challengerName.empty()) {
            return std::unexpected(makeError(ErrorCode::Protocol, "The challenger name is empty"));
        }
        if (otpSeedOrCode.empty()) {
            return std::unexpected(makeError(ErrorCode::Protocol, "The OTP seed or code is empty"));
        }

        std::string otpCode;
        if (isSixDigits(otpSeedOrCode)) {
            otpCode = otpSeedOrCode;
        } else {
            const auto generated = crypto::OtpService::generateTotp(otpSeedOrCode);
            if (!generated) {
                return std::unexpected(makeError(generated.error().code,
                                                 std::format("Cannot generate the TOTP: {}",
                                                             generated.error().message)));
            }
            otpCode = *generated;
        }

        const auto timestamp = timestampMs.value_or(
            std::chrono::duration_cast<std::chrono::milliseconds>(
                std::chrono::system_clock::now().time_since_epoch()).count());

        return UdpPacket{
            .protocolVersion = 1,
            .sequenceNumber = sequenceNumber,
            .timestamp = timestamp,
            .challengerName = challengerName,
            .otpCode = std::move(otpCode),
            .commandText = std::string{kf::toString(command)}
        };
    }

    auto CommandClient::send(const UdpPacket& packet) -> Result<size_t> {
        return sendTo(packet, _config.udpHost, _config.udpPort);
    }

    auto CommandClient::sendTo(const UdpPacket& packet, const std::string& host, int port)
        -> Result<size_t> {
        if (!_udp) {
            return std::unexpected(makeError(ErrorCode::Transport, "The UDP client is not set"));
        }
        return _udp->send(host, port, packet.toJson());
    }

    auto CommandClient::sendCommand(const std::string& challengerName,
                                    const std::string& otpSeedOrCode,
                                    Command command,
                                    uint32_t sequenceNumber) -> Result<size_t> {
        const auto packet = createPacket(challengerName, otpSeedOrCode, command, sequenceNumber);
        if (!packet) {
            return std::unexpected(packet.error());
        }
        return send(*packet);
    }

} // namespace kf
