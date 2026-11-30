// The C ABI: the status codes, the marshalling of the structs and the two
// ways of consuming the stream.
//
// The test is written in C++ but calls the library exactly the way a foreign
// language does: through the C header.

#include "kf/sdk/c/kf_sdk.h"

#include <cstring>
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

    kf_sdk_config deadServerConfig() {
        kf_sdk_config config{};
        std::strncpy(config.base_url, "http://127.0.0.1:1/api", sizeof(config.base_url) - 1);
        std::strncpy(config.udp_host, "127.0.0.1", sizeof(config.udp_host) - 1);
        config.udp_port = 5050;
        return config;
    }

} // namespace

void test_the_abi_version() {
    check(kf_sdk_abi_version() >= 1, "the ABI reports its revision");
}

void test_the_client_is_created_and_destroyed() {
    kf_sdk_config config{};
    std::strncpy(config.base_url, "http://localhost:5000/api", sizeof(config.base_url) - 1);
    std::strncpy(config.udp_host, "127.0.0.1", sizeof(config.udp_host) - 1);
    config.udp_port = 5050;

    kf_sdk_error error{};
    kf_sdk_client* client = kf_sdk_client_create(&config, &error);
    check(client != nullptr, "the client is created");
    check(error.code == KF_SDK_OK, "the error is cleared on success");
    kf_sdk_client_destroy(client);
}

void test_a_failed_call_reports_the_error() {
    const auto config = deadServerConfig();

    kf_sdk_error error{};
    kf_sdk_client* client = kf_sdk_client_create(&config, &error);
    check(client != nullptr, "the client is created");

    const int status = kf_sdk_client_login(client, "bot", "secret", nullptr, &error);
    check(status != KF_SDK_OK, "the login against a dead server fails");
    check(error.message[0] != '\0', "the error carries a message");
    check(error.code == KF_SDK_ERR_TRANSPORT, "the error is a transport error");

    kf_sdk_client_destroy(client);
}

void test_a_null_argument_is_a_protocol_error() {
    kf_sdk_config config{};
    std::strncpy(config.base_url, "http://localhost:5000/api", sizeof(config.base_url) - 1);

    kf_sdk_error error{};
    kf_sdk_client* client = kf_sdk_client_create(&config, &error);

    const int status = kf_sdk_client_match_state(client, nullptr, nullptr, &error);
    check(status == KF_SDK_ERR_PROTOCOL, "a null argument is a protocol error");
    check(error.code == KF_SDK_ERR_PROTOCOL, "the error carries the same code");

    kf_sdk_client_destroy(client);
}

void test_an_unknown_command_number_is_refused() {
    kf_sdk_config config{};
    std::strncpy(config.base_url, "http://localhost:5000/api", sizeof(config.base_url) - 1);

    kf_sdk_error error{};
    kf_sdk_client* client = kf_sdk_client_create(&config, &error);

    const int status = kf_sdk_client_send_command(client, 42, 1, &error);
    check(status == KF_SDK_ERR_PROTOCOL, "a command number outside the enum is refused");

    kf_sdk_client_destroy(client);
}

void test_the_json_escape_hatch() {
    kf_sdk_match_state state{};
    std::strncpy(state.match_id, "1", sizeof(state.match_id) - 1);
    state.turn_number = 5;

    char buffer[512]{};
    const int written = kf_sdk_match_state_to_json(&state, buffer, sizeof(buffer));
    check(written > 0, "the state is written");
    check(std::string(buffer).find("\"matchId\":\"1\"") != std::string::npos, "the JSON carries the id");
    check(std::string(buffer).find("\"turnNumber\":5") != std::string::npos, "the JSON carries the turn");
}

void test_a_frame_becomes_json() {
    kf_sdk_frame frame{};
    std::strncpy(frame.match_id, "42", sizeof(frame.match_id) - 1);
    frame.kind = 1;
    frame.turn_number = 7;

    char buffer[512]{};
    const int written = kf_sdk_frame_to_json(&frame, buffer, sizeof(buffer));
    check(written > 0, "the frame is written");
    check(std::string(buffer).find("\"kind\":\"turn\"") != std::string::npos,
          "the JSON carries the kind of the frame");
}

void test_a_buffer_that_is_too_small_is_refused() {
    kf_sdk_match_state state{};
    std::strncpy(state.match_id, "1", sizeof(state.match_id) - 1);

    char buffer[8]{};
    const int written = kf_sdk_match_state_to_json(&state, buffer, sizeof(buffer));
    check(written == 0, "a buffer that is too small is refused");
}

void test_the_structs_have_a_fixed_layout() {
    check(sizeof(kf_sdk_match_state) > 0, "the match state has a size");
    check(sizeof(kf_sdk_frame) >= sizeof(kf_sdk_match_state), "the frame holds a state");
    check(sizeof(kf_sdk_error) == sizeof(int) + sizeof(int) + 256, "the error has a fixed layout");
}

int main() {
    test_the_abi_version();
    test_the_client_is_created_and_destroyed();
    test_a_failed_call_reports_the_error();
    test_a_null_argument_is_a_protocol_error();
    test_an_unknown_command_number_is_refused();
    test_the_json_escape_hatch();
    test_a_frame_becomes_json();
    test_a_buffer_that_is_too_small_is_refused();
    test_the_structs_have_a_fixed_layout();

    if (failures > 0) {
        std::cerr << failures << " check(s) failed.\n";
        return 1;
    }
    std::cout << "All checks passed.\n";
    return 0;
}
