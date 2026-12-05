// Configuration resolution tests: argument keys, configuration file, and the
// development defaults. The environment layer is exercised in the shell because
// a test process cannot set its own environment.
//
// The checks do not use assert: a release build defines NDEBUG, and assert
// would compile the whole file away.

#include "cfg/ConfigLoader.h"
#include "cfg/AppConfig.h"

#include <filesystem>
#include <fstream>
#include <iostream>
#include <string>
#include <vector>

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

void test_argument_keys() {
    std::vector<std::string> args{
        "kf_client", "send-cmd", "Alice", "s3cret", "hit_main",
        "--udp-port", "5051", "--base-url=http://api.test:9090/v2",
        "--host", "10.0.0.1"};

    auto values = cfg::parseArguments(args);
    check(values.has_value(), "the arguments are parsed");
    check(values && (*values).at("udp-port") == "5051", "the udp port is read");
    check(values && (*values).at("base-url") == "http://api.test:9090/v2",
        "the base url is read, inline value and all");

    // The flags a command owns stay in the argument list.
    check(values && (*values).count("host") == 0, "an unknown flag is not a configuration key");
    check(args.size() == 7, "the unknown flag stays in the arguments");
    check(args[1] == "send-cmd", "the command stays in the arguments");

    // A flag without a value is reported, not silently dropped.
    std::vector<std::string> truncated{"kf_client", "lobby", "--udp-host"};
    auto missing = cfg::parseArguments(truncated);
    check(!missing.has_value(), "a flag without a value is reported");

    std::cout << "[✓] Argument key test passed.\n";
}

void test_development_defaults() {
    const auto app = cfg::resolve(cfg::ConfigValues{});
    check(app.has_value(), "the defaults resolve");
    check(app && app->baseUrl == "http://localhost:5000/api", "the base url is the local API");
    check(app && app->loginUrl == "http://localhost:5000/api/auth/login", "the login url is derived");
    check(app && app->challengerAvatarUrl == "http://localhost:5000/api/challenger/{id}/avatar",
        "the avatar url is derived");
    // The match routes are singular: api/match/{id}/state and api/match/{id}/stream.
    check(app && app->matchStateUrl == "http://localhost:5000/api/match/{id}/state",
        "the match state URL points at the singular match route");
    check(app && app->matchStreamUrl == "http://localhost:5000/api/match/{id}/stream",
        "the match stream URL points at the singular match route");
    check(app && app->udpHost == "127.0.0.1", "the udp host is the local one");
    check(app && app->udpPort == 5050, "the udp port is the local one");

    std::cout << "[✓] Development defaults test passed.\n";
}

void test_base_url_and_single_endpoint() {
    // A new base URL moves every endpoint, except the ones given literally.
    const cfg::ConfigValues values{
        {"base-url", "https://knightfight.example/api/"},
        {"test-url", "https://knightfight.example/health"},
        {"udp-port", "6001"},
    };
    const auto app = cfg::resolve(values);
    check(app.has_value(), "the overrides resolve");
    check(app && app->baseUrl == "https://knightfight.example/api", "the trailing slash is removed");
    check(app && app->publicKeyUrl == "https://knightfight.example/api/auth/public-key",
        "the public key url follows the base url");
    check(app && app->lobbyUrl == "https://knightfight.example/api/lobby",
        "the lobby url follows the base url");
    check(app && app->matchStateUrl == "https://knightfight.example/api/match/{id}/state",
        "the match state url follows the base url");
    check(app && app->matchStreamUrl == "https://knightfight.example/api/match/{id}/stream",
        "the match stream url follows the base url");
    check(app && app->testUrl == "https://knightfight.example/health",
        "the given endpoint is used as it is");
    check(app && app->udpPort == 6001, "the given udp port is used");
    check(app && app->udpHost == "127.0.0.1", "the udp host keeps its default");

    std::cout << "[✓] Base URL and endpoint override test passed.\n";
}

void test_rejected_values() {
    const cfg::ConfigValues unknown{{"base-ur", "http://localhost:8080/api"}};
    check(!cfg::resolve(unknown).has_value(), "an unknown key is rejected");

    const cfg::ConfigValues notANumber{{"udp-port", "5050x"}};
    check(!cfg::resolve(notANumber).has_value(), "a udp port that is not a number is rejected");

    const cfg::ConfigValues outOfRange{{"udp-port", "0"}};
    check(!cfg::resolve(outOfRange).has_value(), "a udp port out of range is rejected");

    const cfg::ConfigValues empty{{"udp-host", ""}};
    check(!cfg::resolve(empty).has_value(), "an empty value is rejected");

    std::cout << "[✓] Rejected values test passed.\n";
}

void test_configuration_file_text() {
    auto values = cfg::parseText(R"({
        "base-url": " http://deployed.host:4040/api ",
        "udp-port": 5051,
        "lobby-url": "http://deployed.host:4040/lobby"
    })");
    check(values.has_value(), "the configuration text is parsed");
    // Surrounding spaces are trimmed, a number is read as its text.
    check(values && (*values).at("base-url") == "http://deployed.host:4040/api",
        "the base url is trimmed");
    check(values && (*values).at("udp-port") == "5051", "a number is read as its text");

    // The file must be a flat object of strings and integers.
    check(!cfg::parseText(R"({"udp-port": true})").has_value(), "a boolean is rejected");
    check(!cfg::parseText("[1, 2]").has_value(), "an array is rejected");
    check(!cfg::parseText("{ not json").has_value(), "broken JSON is rejected");

    std::cout << "[✓] Configuration file text test passed.\n";
}

void test_configuration_file_on_disk() {
    const auto directory = std::filesystem::temp_directory_path();
    const std::filesystem::path file = directory / "kf_client_test_config.json";
    {
        std::ofstream out(file);
        out << R"({"base-url": "http://file.host:1/api", "udp-port": 5051})";
    }

    auto values = cfg::parseFile(file);
    check(values.has_value(), "the configuration file is read");
    check(values && (*values).at("base-url") == "http://file.host:1/api", "the file holds the base url");

    // The whole chain: the file loses to the argument keys.
    std::vector<std::string> args{"kf_client", "lobby", "--config",
                                  file.string(), "--udp-port", "5052"};
    const auto app = cfg::loadAppConfig(args);
    check(app.has_value(), "the configuration file is resolved");
    check(app && app->baseUrl == "http://file.host:1/api", "the file provides the base url");
    check(app && app->lobbyUrl == "http://file.host:1/api/lobby", "the lobby url follows the base url");
    check(app && app->udpPort == 5052, "the argument beats the file");
    check(args.size() == 2, "the configuration flags are taken out of the arguments");
    check(args[1] == "lobby", "the command stays in the arguments");

    std::filesystem::remove(file);
    std::cout << "[✓] Configuration file test passed.\n";
}

int main() {
    test_argument_keys();
    test_development_defaults();
    test_base_url_and_single_endpoint();
    test_rejected_values();
    test_configuration_file_text();
    test_configuration_file_on_disk();

    if (failures == 0) {
        std::cout << "All configuration tests passed!\n";
        return 0;
    }
    std::cerr << failures << " configuration test(s) failed.\n";
    return 1;
}
