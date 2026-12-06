// The HTTP client the tests use instead of the network. A responder decides
// what every call answers; the calls themselves are recorded, so a test can
// check what was sent.

#ifndef KF_SDK_TESTS_FAKEHTTPCLIENT_HPP
#define KF_SDK_TESTS_FAKEHTTPCLIENT_HPP

#include "kf/sdk/http/IHttpClient.hpp"

#include <functional>
#include <string>
#include <utility>
#include <vector>

namespace kf::test {

    class FakeHttpClient final : public http::IHttpClient {
    public:
        struct Call {
            std::string method;
            std::string url;
            std::string body;
            std::string contentType;
            std::string bearerToken;
        };

        /// Answers a call. The responder sees the method and the URL.
        using Responder = std::function<http::HttpResponse(const std::string& method,
                                                           const std::string& url,
                                                           const std::string& body)>;

        std::vector<Call> calls;
        Responder responder;

        [[nodiscard]] auto get(std::string_view url, std::string_view bearerToken)
            -> Result<http::HttpResponse> override {
            calls.push_back({.method = "GET", .url = std::string{url},
                             .body = {}, .contentType = {},
                             .bearerToken = std::string{bearerToken}});
            if (!responder) {
                return std::unexpected(makeError(ErrorCode::Transport, "no responder configured"));
            }
            return responder("GET", std::string{url}, {});
        }

        [[nodiscard]] auto post(std::string_view url, std::string body,
                                std::string_view contentType,
                                std::string_view bearerToken)
            -> Result<http::HttpResponse> override {
            calls.push_back({.method = "POST", .url = std::string{url}, .body = body,
                             .contentType = std::string{contentType},
                             .bearerToken = std::string{bearerToken}});
            if (!responder) {
                return std::unexpected(makeError(ErrorCode::Transport, "no responder configured"));
            }
            return responder("POST", std::string{url}, body);
        }

        [[nodiscard]] auto postMultipart(std::string_view url, const http::MultipartFile& file,
                                        std::string_view bearerToken)
            -> Result<http::HttpResponse> override {
            calls.push_back({.method = "POST", .url = std::string{url},
                             .body = {}, .contentType = {},
                             .bearerToken = std::string{bearerToken}});
            if (!responder) {
                return std::unexpected(makeError(ErrorCode::Transport, "no responder configured"));
            }
            return responder("POST", std::string{url}, std::string(file.data.size(), 'x'));
        }
    };

} // namespace kf::test

#endif // KF_SDK_TESTS_FAKEHTTPCLIENT_HPP
