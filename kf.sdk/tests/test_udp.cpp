// The UDP packet and the transport: the JSON round-trip, the OTP the packet
// is signed with, and the socket seam.
//
// The checks do not use assert: a release build defines NDEBUG, and assert
// would compile the whole file away.

#include "kf/sdk/CommandClient.hpp"
#include "kf/sdk/UdpPacket.hpp"
#include "kf/sdk/crypto/OtpService.h"
#include "tests/support/FakeUdpClient.hpp"

#include <iostream>
#include <memory>
#include <string>

namespace {

    int failures = 0;

    void check(bool condition, const std::string& what) {
        if (!condition) {
            std::cerr << "[FAIL] " << what << "\n";
            ++failures;
        } else {
            std::cout << "[ok] " << what << "\n";
        }
    }

} // namespace

void test_packet_json_serialization() {
    kf::UdpPacket packet{
        .protocolVersion = 1,
        .sequenceNumber = 42,
        .timestamp = 1731000000000,
        .challengerName = "SirLancelot",
        .otpCode = "123456",
        .commandText = "hit_off"
    };

    const std::string jsonStr = packet.toJson();
    check(!jsonStr.empty(), "the packet serializes to JSON");

    const auto parsed = kf::UdpPacket::fromJson(jsonStr);
    check(parsed.has_value(), "the JSON is parsed back into a packet");
    if (!parsed) {
        return;
    }
    check(parsed->protocolVersion == 1, "the protocol version survives the round-trip");
    check(parsed->sequenceNumber == 42, "the sequence number survives the round-trip");
    check(parsed->timestamp == 1731000000000, "the timestamp survives the round-trip");
    check(parsed->challengerName == "SirLancelot", "the challenger name survives the round-trip");
    check(parsed->otpCode == "123456", "the OTP code survives the round-trip");
    check(parsed->commandText == "hit_off", "the command text survives the round-trip");
}

void test_packet_json_errors() {
    const auto notJson = kf::UdpPacket::fromJson("{not json");
    check(!notJson.has_value(), "a payload that is not JSON is refused");
    check(notJson.error().code == kf::ErrorCode::Protocol,
          "the refused payload carries the protocol error code");

    const auto wrongShape = kf::UdpPacket::fromJson(R"({"v":1})");
    check(!wrongShape.has_value(), "a payload that is not a packet is refused");
    check(wrongShape.error().code == kf::ErrorCode::Protocol,
          "the wrong shape carries the protocol error code");
}

void test_packet_creation_with_otp_seed() {
    // Standard RFC 4226 seed "12345678901234567890" in Base32.
    const std::string seed = "GEZDGNBVGY3TQOJQGEZDGNBVGY3TQOJQ";

    auto udp = std::make_shared<kf::test::FakeUdpClient>();
    kf::CommandClient client(kf::Config{}, udp);
    const auto packet = client.createPacket("Galahad", seed, kf::Command::TurnRight, 10, 59000);

    check(packet.has_value(), "the packet is created from an OTP seed");
    if (!packet) {
        return;
    }
    check(packet->protocolVersion == 1, "the packet carries the protocol version 1");
    check(packet->sequenceNumber == 10, "the packet carries the sequence number");
    check(packet->timestamp == 59000, "the packet carries the given timestamp");
    check(packet->challengerName == "Galahad", "the packet carries the challenger name");
    check(packet->commandText == "turn right", "the packet carries the command text");
    check(packet->otpCode.size() == 6, "the packet is signed with a six-digit TOTP");
}

void test_packet_creation_with_direct_otp_code() {
    auto udp = std::make_shared<kf::test::FakeUdpClient>();
    kf::CommandClient client(kf::Config{}, udp);
    const auto packet = client.createPacket("Arthur", "654321", kf::Command::HitMain, 1, 123456789);

    check(packet.has_value(), "the packet is created from a direct OTP code");
    if (!packet) {
        return;
    }
    check(packet->otpCode == "654321", "the packet carries the given OTP code");
    check(packet->commandText == "hit_main", "the packet carries the command text");
}

int main() {
    test_packet_json_serialization();
    test_packet_json_errors();
    test_packet_creation_with_otp_seed();
    test_packet_creation_with_direct_otp_code();

    if (failures == 0) {
        std::cout << "All UDP tests passed.\n";
        return 0;
    }
    std::cerr << failures << " UDP test(s) failed.\n";
    return 1;
}
