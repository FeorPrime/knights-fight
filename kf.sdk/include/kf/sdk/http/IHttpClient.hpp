// The HTTP transport of the SDK. Every call answers with the SDK's error type,
// so a caller always knows whether it got a response or a reason - and the
// reason is machine-readable, not only a message.

#ifndef KF_SDK_HTTP_IHTTPCLIENT_HPP
#define KF_SDK_HTTP_IHTTPCLIENT_HPP

#include "kf/sdk/Error.hpp"

#include <cstddef>
#include <string>
#include <string_view>
#include <vector>

namespace kf::http {

    struct HttpResponse {
        int status{};
        std::string body;
    };

    /// A single file part of a multipart/form-data request.
    struct MultipartFile {
        std::string fieldName;
        std::string fileName;
        std::string contentType;
        std::vector<std::byte> data;
    };

    class IHttpClient {
    public:
        virtual ~IHttpClient() = default;

        /// Gets a URL. When `bearerToken` is not empty it travels as
        /// "Authorization: Bearer <token>" - the protected endpoints need it.
        [[nodiscard]] virtual auto get(std::string_view url,
                                       std::string_view bearerToken = {}) -> Result<HttpResponse> = 0;

        /// Posts a body. When `bearerToken` is not empty it travels as
        /// "Authorization: Bearer <token>".
        [[nodiscard]] virtual auto post(std::string_view url, std::string body,
                                        std::string_view contentType,
                                        std::string_view bearerToken = {}) -> Result<HttpResponse> = 0;

        /// Posts one file part as multipart/form-data with a bearer token.
        [[nodiscard]] virtual auto postMultipart(std::string_view url,
                                                const MultipartFile& file,
                                                std::string_view bearerToken) -> Result<HttpResponse> = 0;
    };

} // namespace kf::http

#endif // KF_SDK_HTTP_IHTTPCLIENT_HPP
