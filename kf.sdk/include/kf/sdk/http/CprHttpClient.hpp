//
// Created by Бесхмельницкий Антон on 19.10.2026.
//
#ifndef KF_SDK_HTTP_CPRHTTPCLIENT_HPP
#define KF_SDK_HTTP_CPRHTTPCLIENT_HPP

#include "kf/sdk/http/IHttpClient.hpp"

#include <string_view>

namespace kf::http {

    /// The cpr-backed HTTP client. cpr itself stays in the implementation: no
    /// public header of the SDK may include cpr/cpr.h.
    class CprHttpClient final : public IHttpClient {
    public:
        [[nodiscard]] auto get(std::string_view url, std::string_view bearerToken)
            -> Result<HttpResponse> override;

        [[nodiscard]] auto post(std::string_view url, std::string body,
                                std::string_view contentType, std::string_view bearerToken)
            -> Result<HttpResponse> override;

        [[nodiscard]] auto postMultipart(std::string_view url, const MultipartFile& file,
                                        std::string_view bearerToken)
            -> Result<HttpResponse> override;
    };

} // namespace kf::http

#endif // KF_SDK_HTTP_CPRHTTPCLIENT_HPP
