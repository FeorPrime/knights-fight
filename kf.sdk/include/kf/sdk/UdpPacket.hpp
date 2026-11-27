#ifndef KF_SDK_UDPPACKET_HPP
#define KF_SDK_UDPPACKET_HPP

#include "kf/sdk/Error.hpp"

#include <cstdint>
#include <format>
#include <nlohmann/json.hpp>
#include <string>

namespace kf {

    struct UdpPacket {
        uint8_t protocolVersion = 1; // "v"
        uint32_t sequenceNumber = 0; // "seq"
        int64_t timestamp = 0;       // "ts" (unix milliseconds)
        std::string challengerName;  // "n"
        std::string otpCode;         // "otp"
        std::string commandText;     // "cmd"

        [[nodiscard]] std::string toJson() const {
            nlohmann::json j;
            to_json(j, *this);
            return j.dump();
        }

        /// Reads a packet out of its JSON. The parsing never throws: a payload
        /// that is not JSON, or one that does not carry the packet's fields, is
        /// a protocol error.
        [[nodiscard]] static auto fromJson(const std::string& jsonStr) -> Result<UdpPacket> {
            auto j = nlohmann::json::parse(jsonStr, nullptr, false);
            if (j.is_discarded()) {
                return std::unexpected(makeError(ErrorCode::Protocol, "Invalid JSON for UdpPacket"));
            }
            try {
                UdpPacket p;
                from_json(j, p);
                return p;
            } catch (const std::exception& e) {
                return std::unexpected(
                    makeError(ErrorCode::Protocol,
                              std::format("The UDP packet does not match its shape: {}", e.what())));
            }
        }

        friend void to_json(nlohmann::json& j, const UdpPacket& p) {
            j = nlohmann::json{
                {"v", p.protocolVersion},
                {"seq", p.sequenceNumber},
                {"ts", p.timestamp},
                {"n", p.challengerName},
                {"otp", p.otpCode},
                {"cmd", p.commandText}
            };
        }

        friend void from_json(const nlohmann::json& j, UdpPacket& p) {
            j.at("v").get_to(p.protocolVersion);
            j.at("seq").get_to(p.sequenceNumber);
            j.at("ts").get_to(p.timestamp);
            j.at("n").get_to(p.challengerName);
            j.at("otp").get_to(p.otpCode);
            j.at("cmd").get_to(p.commandText);
        }
    };

} // namespace kf

#endif // KF_SDK_UDPPACKET_HPP
