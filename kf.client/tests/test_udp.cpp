// The UDP packet: the JSON round-trip, the OTP the packet is signed with, and
// the grammar of the game commands.
//
// The checks do not use assert: a release build defines NDEBUG, and assert
// would compile the whole file away.

#include "kf/sdk/crypto/OtpService.h"
#include "kf/sdk/UdpPacket.hpp"
#include "services/UdpCommandService.h"

#include <chrono>
#include <iostream>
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

    std::string jsonStr = packet.toJson();
    check(!jsonStr.empty(), "the packet serializes to JSON");

    auto parsed = kf::UdpPacket::fromJson(jsonStr);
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

    std::cout << "[✓] UDP packet JSON serialization test passed.\n";
}

void test_packet_json_errors() {
    // A payload that is not JSON at all.
    auto notJson = kf::UdpPacket::fromJson("{not json");
    check(!notJson.has_value(), "a payload that is not JSON is refused");
    if (notJson) {
        return;
    }
    check(notJson.error().code == kf::ErrorCode::Protocol,
          "the refused payload carries the protocol error code");
    check(!notJson.error().message.empty(), "the refused payload carries a message");

    // JSON that is not a packet: the fields are missing.
    auto wrongShape = kf::UdpPacket::fromJson(R"({"v":1})");
    check(!wrongShape.has_value(), "a payload that is not a packet is refused");
    if (wrongShape) {
        return;
    }
    check(wrongShape.error().code == kf::ErrorCode::Protocol,
          "the wrong shape carries the protocol error code");
    check(!wrongShape.error().message.empty(), "the wrong shape carries a message");

    std::cout << "[✓] UDP packet JSON error test passed.\n";
}

void test_packet_creation_with_otp_seed() {
    // Standard RFC 4226 seed "12345678901234567890" in Base32 = GEZDGNBVGY3TQOJQGEZDGNBVGY3TQOJQ
    std::string seed = "GEZDGNBVGY3TQOJQGEZDGNBVGY3TQOJQ";
    int64_t fixedTime = 59; // T = 59s -> TOTP for SHA1 at T=59s (step 30) = 287082

    auto packetResult = services::UdpCommandService::createPacket(
        "Galahad",
        seed,
        "turn right",
        10,
        fixedTime * 1000
    );

    check(packetResult.has_value(), "the packet is created from an OTP seed");
    if (!packetResult) {
        return;
    }
    check(packetResult->protocolVersion == 1, "the packet carries the protocol version 1");
    check(packetResult->sequenceNumber == 10, "the packet carries the sequence number");
    check(packetResult->timestamp == fixedTime * 1000, "the packet carries the given timestamp");
    check(packetResult->challengerName == "Galahad", "the packet carries the challenger name");
    check(packetResult->commandText == "turn right", "the packet carries the command text");

    // The code of this seed at T = 59 s is the RFC 4226 code 287082. The
    // packet carries the TOTP of the seed for the moment it is created - the
    // service reads the clock, not the timestamp it is handed - so the value
    // below is the fixed one and the packet's own code is checked against the
    // current 30-second step. Both steps are accepted: the two clock reads
    // can straddle a step boundary.
    auto rfc = kf::crypto::OtpService::generateTotp(seed, fixedTime, 30, 6, kf::crypto::OtpHashAlgorithm::Sha1);
    check(rfc && *rfc == "287082", "the TOTP of the seed at T = 59 s is the RFC 4226 code 287082");

    const int64_t now = std::chrono::duration_cast<std::chrono::seconds>(
        std::chrono::system_clock::now().time_since_epoch()).count();
    const int64_t step = now / 30;
    auto current = kf::crypto::OtpService::generateTotp(seed, step * 30, 30, 6, kf::crypto::OtpHashAlgorithm::Sha1);
    auto previous = kf::crypto::OtpService::generateTotp(seed, (step - 1) * 30, 30, 6, kf::crypto::OtpHashAlgorithm::Sha1);
    check(current && previous &&
            (packetResult->otpCode == *current || packetResult->otpCode == *previous),
        "the packet is signed with the TOTP of the seed");

    std::cout << "[✓] UDP packet creation with OTP seed test passed.\n";
}

void test_packet_creation_with_direct_otp_code() {
    auto packetResult = services::UdpCommandService::createPacket(
        "Arthur",
        "654321",
        "hit_main",
        1,
        123456789
    );

    check(packetResult.has_value(), "the packet is created from a direct OTP code");
    if (!packetResult) {
        return;
    }
    check(packetResult->otpCode == "654321", "the packet carries the given OTP code");
    check(packetResult->commandText == "hit_main", "the packet carries the command text");

    std::cout << "[✓] UDP packet creation with direct OTP code test passed.\n";
}

void test_standard_game_commands() {
    check(services::UdpCommandService::isStandardGameCommand("move"), "\"move\" is a game command");
    check(services::UdpCommandService::isStandardGameCommand("MOVE"), "\"MOVE\" is a game command");
    check(services::UdpCommandService::isStandardGameCommand(" hit_main "), "\" hit_main \" is a game command");
    check(services::UdpCommandService::isStandardGameCommand("HIT_OFF"), "\"HIT_OFF\" is a game command");
    check(services::UdpCommandService::isStandardGameCommand("turn left"), "\"turn left\" is a game command");
    check(services::UdpCommandService::isStandardGameCommand("TURN RIGHT"), "\"TURN RIGHT\" is a game command");

    // The old grammar is not a spec verb: a bare direction or a missing side is rejected.
    check(!services::UdpCommandService::isStandardGameCommand("move up"), "\"move up\" is not a game command");
    check(!services::UdpCommandService::isStandardGameCommand("use hand_left"), "\"use hand_left\" is not a game command");
    check(!services::UdpCommandService::isStandardGameCommand("hit_left"), "\"hit_left\" is not a game command");
    check(!services::UdpCommandService::isStandardGameCommand("hit main"), "\"hit main\" is not a game command");
    check(!services::UdpCommandService::isStandardGameCommand("turn around"), "\"turn around\" is not a game command");
    check(!services::UdpCommandService::isStandardGameCommand("turnleft"), "\"turnleft\" is not a game command");
    check(!services::UdpCommandService::isStandardGameCommand("jump up"), "\"jump up\" is not a game command");
    check(!services::UdpCommandService::isStandardGameCommand("attack"), "\"attack\" is not a game command");
    check(!services::UdpCommandService::isStandardGameCommand(""), "the empty command is not a game command");

    std::cout << "[✓] Standard game command pattern validation test passed.\n";
}

int main() {
    test_packet_json_serialization();
    test_packet_json_errors();
    test_packet_creation_with_otp_seed();
    test_packet_creation_with_direct_otp_code();
    test_standard_game_commands();

    if (failures == 0) {
        std::cout << "All UDP tests passed successfully!\n";
        return 0;
    }
    std::cerr << failures << " UDP test(s) failed.\n";
    return 1;
}
