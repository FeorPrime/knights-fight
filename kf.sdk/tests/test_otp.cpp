// The Base32 round-trip and the RFC 4226 / RFC 6238 test vectors.
//
// The checks do not use assert: a release build defines NDEBUG, and assert
// would compile the whole file away.

#include "kf/sdk/crypto/OtpService.h"
#include "kf/sdk/crypto/Base32.h"
#include "kf/sdk/crypto/Base64.h"
#include "kf/sdk/crypto/JwtPayload.h"

#include <format>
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

void test_base32() {
    std::string text = "Hello World!";
    auto encoded = kf::crypto::base32Encode(text);
    auto decoded = kf::crypto::base32Decode(encoded);
    check(decoded.has_value(), "the Base32 text decodes");
    if (!decoded) {
        return;
    }
    std::string decodedStr(reinterpret_cast<const char*>(decoded->data()), decoded->size());
    check(decodedStr == text, "the decoded text is the original text");
    std::cout << "[✓] Base32 encode/decode test passed.\n";
}

void test_rfc4226() {
    // RFC 4226 test secret: "12345678901234567890" (ASCII bytes)
    std::string secret = "12345678901234567890";
    auto secretBytes = std::as_bytes(std::span{secret.data(), secret.size()});

    const std::pair<uint64_t, std::string> expected[] = {
        {0, "755224"},
        {1, "287082"},
        {2, "359152"},
        {3, "969429"},
        {4, "338314"},
        {5, "254676"},
        {6, "287922"},
        {7, "162583"},
        {8, "399871"},
        {9, "520489"}
    };

    for (const auto& [counter, exp] : expected) {
        auto otp = kf::crypto::OtpService::generateHotp(secretBytes, counter, 6, kf::crypto::OtpHashAlgorithm::Sha1);
        check(otp.has_value(),
            std::format("the HOTP of counter {} is generated", counter));
        check(otp && *otp == exp,
            std::format("the HOTP of counter {} is {}", counter, exp));
    }
    std::cout << "[✓] RFC 4226 HOTP test vectors passed.\n";
}

void test_rfc6238() {
    // RFC 6238 SHA-1 test key: 20 bytes ASCII "12345678901234567890"
    std::string secretSha1 = "12345678901234567890";
    auto secretSha1Bytes = std::as_bytes(std::span{secretSha1.data(), secretSha1.size()});

    struct Vector {
        int64_t time;
        std::string exp8;
        std::string exp6;
    };

    const Vector vectors[] = {
        {59, "94287082", "287082"},
        {1111111109, "07081804", "081804"},
        {1111111111, "14050471", "050471"},
        {1234567890, "89005924", "005924"},
        {2000000000, "69279037", "279037"},
        {20000000000, "65353130", "353130"}
    };

    for (const auto& v : vectors) {
        auto otp8 = kf::crypto::OtpService::generateTotp(secretSha1Bytes, v.time, 30, 8, kf::crypto::OtpHashAlgorithm::Sha1);
        check(otp8.has_value(),
            std::format("the 8-digit SHA-1 TOTP of T = {} is generated", v.time));
        check(otp8 && *otp8 == v.exp8,
            std::format("the 8-digit SHA-1 TOTP of T = {} is {}", v.time, v.exp8));

        auto otp6 = kf::crypto::OtpService::generateTotp(secretSha1Bytes, v.time, 30, 6, kf::crypto::OtpHashAlgorithm::Sha1);
        check(otp6.has_value(),
            std::format("the 6-digit SHA-1 TOTP of T = {} is generated", v.time));
        check(otp6 && *otp6 == v.exp6,
            std::format("the 6-digit SHA-1 TOTP of T = {} is {}", v.time, v.exp6));
    }
    std::cout << "[✓] RFC 6238 TOTP SHA-1 test vectors passed.\n";

    // RFC 6238 SHA-256 test key: 32 bytes ASCII "12345678901234567890123456789012"
    std::string secretSha256 = "12345678901234567890123456789012";
    auto secretSha256Bytes = std::as_bytes(std::span{secretSha256.data(), secretSha256.size()});

    const std::pair<int64_t, std::string> sha256Vectors[] = {
        {59, "46119246"},
        {1111111109, "68084774"},
        {1111111111, "67062674"},
        {1234567890, "91819424"},
        {2000000000, "90698825"},
        {20000000000, "77737706"}
    };

    for (const auto& [time, exp8] : sha256Vectors) {
        auto otp = kf::crypto::OtpService::generateTotp(secretSha256Bytes, time, 30, 8, kf::crypto::OtpHashAlgorithm::Sha256);
        check(otp.has_value(),
            std::format("the 8-digit SHA-256 TOTP of T = {} is generated", time));
        check(otp && *otp == exp8,
            std::format("the 8-digit SHA-256 TOTP of T = {} is {}", time, exp8));
    }
    std::cout << "[✓] RFC 6238 TOTP SHA-256 test vectors passed.\n";

    // RFC 6238 SHA-512 test key: 64 bytes ASCII "1234567890123456789012345678901234567890123456789012345678901234"
    std::string secretSha512 = "1234567890123456789012345678901234567890123456789012345678901234";
    auto secretSha512Bytes = std::as_bytes(std::span{secretSha512.data(), secretSha512.size()});

    const std::pair<int64_t, std::string> sha512Vectors[] = {
        {59, "90693936"},
        {1111111109, "25091201"},
        {1111111111, "99943326"},
        {1234567890, "93441116"},
        {2000000000, "38618901"},
        {20000000000, "47863826"}
    };

    for (const auto& [time, exp8] : sha512Vectors) {
        auto otp = kf::crypto::OtpService::generateTotp(secretSha512Bytes, time, 30, 8, kf::crypto::OtpHashAlgorithm::Sha512);
        check(otp.has_value(),
            std::format("the 8-digit SHA-512 TOTP of T = {} is generated", time));
        check(otp && *otp == exp8,
            std::format("the 8-digit SHA-512 TOTP of T = {} is {}", time, exp8));
    }
    std::cout << "[✓] RFC 6238 TOTP SHA-512 test vectors passed.\n";
}

void test_errors_are_kf_errors() {
    // The crypto primitives answer with kf::Error, like the rest of the SDK.
    const auto badSeed = kf::crypto::base32Decode("not!base32");
    check(!badSeed.has_value(), "an invalid Base32 seed is refused");
    check(!badSeed && badSeed.error().code == kf::ErrorCode::Crypto,
          "an invalid Base32 seed is a Crypto error");
    check(!badSeed && !badSeed.error().message.empty(), "the Base32 error carries a message");

    const auto noDigits = kf::crypto::OtpService::generateHotp(std::string_view{"GEZDGNBV"}, 0, 0);
    check(!noDigits && noDigits.error().code == kf::ErrorCode::Crypto,
          "zero digits is a Crypto error");

    const auto badJwt = kf::crypto::extractSubject("no-dots-here");
    check(!badJwt && badJwt.error().code == kf::ErrorCode::Protocol,
          "a JWT without a payload is a Protocol error");

    // header.{"sub":"42"}.signature
    const auto goodJwt = kf::crypto::extractSubject("e30.eyJzdWIiOiI0MiJ9.sig");
    check(goodJwt && *goodJwt == 42, "the subject of a well-formed JWT is read");
    std::cout << "[✓] Crypto errors are kf::Error.\n";
}

int main() {
    test_base32();
    test_rfc4226();
    test_rfc6238();
    test_errors_are_kf_errors();

    if (failures == 0) {
        std::cout << "All OTP tests passed!\n";
        return 0;
    }
    std::cerr << failures << " OTP test(s) failed.\n";
    return 1;
}
