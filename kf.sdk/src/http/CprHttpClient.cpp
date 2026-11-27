//
// Created by Бесхмельницкий Антон on 19.10.2026.
//

#include "kf/sdk/http/CprHttpClient.hpp"

#include <cpr/cpr.h>

#include <format>
#include <new>
#include <utility>

namespace kf::http {

    namespace {

        /// The header the bearer token travels in. An empty token travels in no
        /// header at all - the anonymous endpoints must not see an empty
        /// "Authorization: Bearer".
        [[nodiscard]] auto authorizationHeader(std::string_view bearerToken) -> cpr::Header {
            cpr::Header header;
            if (!bearerToken.empty()) {
                header["Authorization"] = "Bearer " + std::string{bearerToken};
            }
            return header;
        }

    } // namespace

    auto CprHttpClient::get(std::string_view url, std::string_view bearerToken)
        -> Result<HttpResponse>
    {
        try {
            cpr::Session session;
            session.SetUrl(cpr::Url{std::string{url}});
            session.SetHeader(authorizationHeader(bearerToken));

            const auto r = session.Get();
            if (r.error.code != cpr::ErrorCode::OK) {
                return std::unexpected(makeError(ErrorCode::Transport,
                                                 std::format("GET {} failed: {}", url, r.error.message)));
            }
            return HttpResponse{static_cast<int>(r.status_code), std::move(r.text)};
        } catch (const std::bad_alloc&) {
            return std::unexpected(makeError(ErrorCode::OutOfMemory, "The SDK ran out of memory."));
        } catch (...) {
            return std::unexpected(makeError(ErrorCode::Transport, "The GET request failed."));
        }
    }

    auto CprHttpClient::post(std::string_view url, std::string body,
                             std::string_view contentType, std::string_view bearerToken)
        -> Result<HttpResponse>
    {
        try {
            auto header = authorizationHeader(bearerToken);
            header["Content-Type"] = std::string{contentType};

            cpr::Session session;
            session.SetUrl(cpr::Url{std::string{url}});
            session.SetHeader(header);
            session.SetBody(cpr::Body{std::move(body)});

            const auto r = session.Post();
            if (r.error.code != cpr::ErrorCode::OK) {
                return std::unexpected(makeError(ErrorCode::Transport,
                                                 std::format("POST {} failed: {}", url, r.error.message)));
            }
            return HttpResponse{static_cast<int>(r.status_code), std::move(r.text)};
        } catch (const std::bad_alloc&) {
            return std::unexpected(makeError(ErrorCode::OutOfMemory, "The SDK ran out of memory."));
        } catch (...) {
            return std::unexpected(makeError(ErrorCode::Transport, "The POST request failed."));
        }
    }

    auto CprHttpClient::postMultipart(std::string_view url, const MultipartFile& file,
                                      std::string_view bearerToken)
        -> Result<HttpResponse>
    {
        try {
            // cpr::Buffer takes a pair of iterators, not a pointer and a length.
            auto buffer = cpr::Buffer{
                file.data.begin(),
                file.data.end(),
                file.fileName.c_str()
            };

            auto multipart = cpr::Multipart{
                cpr::Part{file.fieldName, buffer, file.contentType}
            };

            cpr::Session session;
            session.SetUrl(cpr::Url{std::string{url}});
            session.SetHeader(authorizationHeader(bearerToken));
            session.SetMultipart(multipart);

            const auto r = session.Post();
            if (r.error.code != cpr::ErrorCode::OK) {
                return std::unexpected(makeError(ErrorCode::Transport,
                                                 std::format("POST {} failed: {}", url, r.error.message)));
            }
            return HttpResponse{static_cast<int>(r.status_code), std::move(r.text)};
        } catch (const std::bad_alloc&) {
            return std::unexpected(makeError(ErrorCode::OutOfMemory, "The SDK ran out of memory."));
        } catch (...) {
            return std::unexpected(makeError(ErrorCode::Transport, "The POST request failed."));
        }
    }

} // namespace kf::http
