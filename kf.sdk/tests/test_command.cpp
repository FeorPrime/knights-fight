// The game commands: the packet they travel in, the TOTP that signs it and
// the grammar the server accepts.

#include "kf/sdk/CommandClient.hpp"
#include "tests/support/FakeUdpClient.hpp"

#include <iostream>
#include <memory>
#include <nlohmann/json.hpp>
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

void test_the_packet_carries_the_command() {
    auto udp = std::make_shared<kf::test::FakeUdpClient>();
    udp->reportedSize = 128;

    kf::CommandClient client(kf::Config{}, udp);
    const auto sent = client.sendCommand("bot", "JBSWY3DPEHPK3PXP", kf::Command::HitMain, 42);

    check(sent.has_value(), "the command is sent");
    check(sent && *sent == 128, "the sent size is reported");
    check(udp->sent.size() == 1, "one packet");
    check(udp->sent[0].host == "127.0.0.1", "the host");
    check(udp->sent[0].port == 5050, "the port");

    const auto parsed = nlohmann::json::parse(udp->sent[0].message);
    check(parsed["n"] == "bot", "the packet names the challenger");
    check(parsed["cmd"] == "hit_main", "the packet carries the command");
    check(parsed["seq"] == 42, "the packet carries the sequence number");
    check(parsed["v"] == 1, "the protocol version");
    check(parsed["otp"].get<std::string>().size() == 6, "the OTP is six digits");
}

void test_a_six_digit_code_is_used_as_it_is() {
    auto udp = std::make_shared<kf::test::FakeUdpClient>();

    kf::CommandClient client(kf::Config{}, udp);
    const auto sent = client.sendCommand("bot", "123456", kf::Command::Move);

    check(sent.has_value(), "the command is sent");
    const auto parsed = nlohmann::json::parse(udp->sent[0].message);
    check(parsed["otp"] == "123456", "the code is used as it is");
    check(parsed["cmd"] == "move", "the command");
}

void test_the_empty_arguments_are_refused() {
    auto udp = std::make_shared<kf::test::FakeUdpClient>();

    kf::CommandClient client(kf::Config{}, udp);

    check(!client.sendCommand("", "seed", kf::Command::Move).has_value(),
          "an empty name is refused");
    check(!client.sendCommand("bot", "", kf::Command::Move).has_value(),
          "an empty seed is refused");
    check(udp->sent.empty(), "nothing was sent");
}

void test_a_packet_can_go_to_an_explicit_host() {
    auto udp = std::make_shared<kf::test::FakeUdpClient>();

    kf::CommandClient client(kf::Config{}, udp);
    const auto packet = client.createPacket("bot", "123456", kf::Command::TurnLeft, 7);
    check(packet.has_value(), "the packet is built");

    const auto sent = client.sendTo(*packet, "10.0.0.2", 5051);
    check(sent.has_value(), "the packet is sent");
    check(udp->sent.back().host == "10.0.0.2", "the explicit host");
    check(udp->sent.back().port == 5051, "the explicit port");
}

int main() {
    test_the_packet_carries_the_command();
    test_a_six_digit_code_is_used_as_it_is();
    test_the_empty_arguments_are_refused();
    test_a_packet_can_go_to_an_explicit_host();

    if (failures > 0) {
        std::cerr << failures << " check(s) failed.\n";
        return 1;
    }
    std::cout << "All checks passed.\n";
    return 0;
}
