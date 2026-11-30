#ifndef KF_CLIENT_CLIAPP_H
#define KF_CLIENT_CLIAPP_H

#include "cfg/AppConfig.h"
#include "kf/sdk/Client.hpp"
#include "kf/sdk/Config.hpp"

#include <expected>
#include <memory>
#include <span>
#include <string>
#include <string_view>
#include <vector>

namespace cli {

    // The result of a successful login: the challenger's id, its JWT and its OTP seed.
    struct AuthenticatedChallenger {
        long id;
        std::string jwt;
        std::string otpSeed;
    };

    class CliApp {
    public:
        explicit CliApp(cfg::AppConfig cfg = {});

        // Runs the CLI with given argc/argv arguments, returns exit code
        int run(int argc, char* argv[]);
        int run(std::span<const std::string_view> args);

        void printUsage(std::string_view programName) const;

    private:
        // The SDK's configuration, built from the client's own. The client's
        // endpoints are absolute URLs, so they travel as they are.
        [[nodiscard]] auto sdkConfig() const -> kf::Config;

        // A client of the SDK, with the transports the command needs.
        [[nodiscard]] auto sdkClient() const -> std::shared_ptr<kf::Client>;

        int executeCreate(const std::vector<std::string>& args);
        int executeLogin(const std::vector<std::string>& args);
        int executeReady(const std::vector<std::string>& args);
        int executeLobby(const std::vector<std::string>& args);
        int executeMatch(const std::vector<std::string>& args);
        int executeWatch(const std::vector<std::string>& args);
        int executePlay(const std::vector<std::string>& args);
        int executeSendCmd(const std::vector<std::string>& args);
        int executeAvatar(const std::vector<std::string>& args);

        // Logs in and returns the challenger's id together with its JWT and its OTP seed.
        std::expected<AuthenticatedChallenger, std::string> authenticate(
            const std::string& name, const std::string& secret);

        // Runs the interactive prompt of a match: the board is redrawn live while the
        // typed commands are sent to the match over UDP.
        int runMatchPrompt(const std::string& name,
                           const std::string& matchId,
                           const std::shared_ptr<kf::Client>& client);

        cfg::AppConfig cfg_;
    };

} // namespace cli

#endif // KF_CLIENT_CLIAPP_H
