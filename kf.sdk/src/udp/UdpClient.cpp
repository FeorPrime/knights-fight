#include "kf/sdk/udp/UdpClient.hpp"

#include <cstring>
#include <format>

#ifdef _WIN32
#include <winsock2.h>
#include <ws2tcpip.h>
#pragma comment(lib, "ws2_32.lib")
#else
#include <arpa/inet.h>
#include <netdb.h>
#include <netinet/in.h>
#include <sys/socket.h>
#include <sys/types.h>
#include <unistd.h>
#endif

namespace kf::udp {

    namespace {
#ifdef _WIN32
        class WinsockInit {
        public:
            WinsockInit() {
                WSADATA wsaData;
                WSAStartup(MAKEWORD(2, 2), &wsaData);
            }
            ~WinsockInit() {
                WSACleanup();
            }
        };

        void ensureWinsock() {
            static WinsockInit init;
        }

        void closeSocket(SOCKET s) {
            closesocket(s);
        }
#else
        void ensureWinsock() {}

        void closeSocket(int s) {
            close(s);
        }
#endif
    } // namespace

    UdpClient::UdpClient() {
        ensureWinsock();
    }

    UdpClient::~UdpClient() = default;

    auto UdpClient::send(const std::string& host, int port,
                         std::span<const std::byte> data) -> Result<size_t> {
        if (data.empty()) {
            return std::unexpected(makeError(ErrorCode::Transport,
                                             "Cannot send an empty UDP packet."));
        }

        struct addrinfo hints{};
        hints.ai_family = AF_UNSPEC;
        hints.ai_socktype = SOCK_DGRAM;
        hints.ai_protocol = IPPROTO_UDP;

        struct addrinfo* res = nullptr;
        const std::string portStr = std::to_string(port);
        const int err = getaddrinfo(host.c_str(), portStr.c_str(), &hints, &res);
        if (err != 0) {
            return std::unexpected(makeError(
                ErrorCode::Transport,
                std::format("getaddrinfo failed for {}:{}: {}", host, port, gai_strerror(err))));
        }

#ifdef _WIN32
        SOCKET sockfd = socket(res->ai_family, res->ai_socktype, res->ai_protocol);
        const auto addressLength = static_cast<int>(res->ai_addrlen);
        if (sockfd == INVALID_SOCKET) {
            freeaddrinfo(res);
            return std::unexpected(makeError(
                ErrorCode::Transport,
                std::format("Failed to create the UDP socket: WSAGetLastError={}",
                            WSAGetLastError())));
        }
#else
        int sockfd = socket(res->ai_family, res->ai_socktype, res->ai_protocol);
        const auto addressLength = static_cast<socklen_t>(res->ai_addrlen);
        if (sockfd < 0) {
            freeaddrinfo(res);
            return std::unexpected(makeError(
                ErrorCode::Transport,
                std::format("Failed to create the UDP socket: {}", strerror(errno))));
        }
#endif

        const auto sent = sendto(
            sockfd,
            reinterpret_cast<const char*>(data.data()),
            static_cast<int>(data.size()),
            0,
            res->ai_addr,
            addressLength);

        freeaddrinfo(res);
        closeSocket(sockfd);

        if (sent < 0) {
#ifdef _WIN32
            return std::unexpected(makeError(
                ErrorCode::Transport,
                std::format("sendto failed: WSAGetLastError={}", WSAGetLastError())));
#else
            return std::unexpected(makeError(
                ErrorCode::Transport,
                std::format("sendto failed: {}", strerror(errno))));
#endif
        }

        return static_cast<size_t>(sent);
    }

    auto UdpClient::send(const std::string& host, int port,
                         std::string_view message) -> Result<size_t> {
        return send(host, port, std::as_bytes(std::span{message.data(), message.size()}));
    }

} // namespace kf::udp
