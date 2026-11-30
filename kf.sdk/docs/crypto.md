# The crypto primitives

Everything the encrypted handshake and the signed game commands need.

```cpp
#include "kf/sdk/crypto/Base32.h"
#include "kf/sdk/crypto/Base64.h"
#include "kf/sdk/crypto/OtpService.h"
#include "kf/sdk/crypto/ClientKeyManager.h"
#include "kf/sdk/crypto/IRsaEncryptor.h"
#include "kf/sdk/crypto/OpensslRsaEncryptor.h"
#include "kf/sdk/crypto/AesGcmDecryptor.h"
#include "kf/sdk/crypto/JwtPayload.h"
```

The namespace is `kf::crypto`.

> **These primitives answer with `kf::Result<T>`**, like the rest of the SDK. A failure of
> the primitive is `ErrorCode::Crypto`; a malformed JWT in `extractSubject` is
> `ErrorCode::Protocol`. See [errors.md](errors.md).

## Base32

```cpp
[[nodiscard]] auto base32Encode(std::span<const std::byte> in, bool pad = false) -> std::string;
[[nodiscard]] auto base32Encode(std::string_view in, bool pad = false) -> std::string;
[[nodiscard]] auto base32Decode(std::string_view in) -> std::expected<std::vector<std::byte>, std::string>;
```

```cpp
const auto encoded = kf::crypto::base32Encode("my_seed");
// "NV4V643FMVSA"
const auto padded = kf::crypto::base32Encode("my_seed", true);
// "NV4V643FMVSA===="

const auto bytes = kf::crypto::base32Decode("NV4V643FMVSA");
if (bytes) {
    // *bytes is the seed
}
```

The padding is **off by default**. The OTP seeds the server hands out are unpadded, so the
default matches what the protocol uses.

## Base64

```cpp
[[nodiscard]] auto base64Encode(std::span<const std::byte> in) -> std::string;
[[nodiscard]] auto base64Encode(std::string_view in) -> std::string;
[[nodiscard]] auto base64Decode(std::string_view in) -> std::expected<std::vector<std::byte>, std::string>;
[[nodiscard]] auto base64UrlDecode(std::string_view in) -> std::expected<std::string, std::string>;
```

`base64UrlDecode` is the **JWT** flavour: `-` and `_` stand in for `+` and `/`. It answers
with the decoded **text**, not bytes — the JWT payload is JSON.

```cpp
const auto payload = kf::crypto::base64UrlDecode(jwtPayloadPart);
if (payload) {
    const auto json = nlohmann::json::parse(*payload);
}
```

## The OTP

```cpp
enum class OtpHashAlgorithm { Sha1, Sha256, Sha512 };

class OtpService {
public:
    static constexpr int DEFAULT_DIGITS = 6;
    static constexpr int DEFAULT_STEP_SECONDS = 30;

    [[nodiscard]] static auto resolveSeedBytes(std::string_view seed) -> std::vector<std::byte>;

    [[nodiscard]] static auto generateHotp(std::span<const std::byte> seedBytes, uint64_t counter,
                                           int digits = DEFAULT_DIGITS,
                                           OtpHashAlgorithm algorithm = OtpHashAlgorithm::Sha1)
        -> std::expected<std::string, std::string>;
    [[nodiscard]] static auto generateHotp(std::string_view seed, uint64_t counter, ...)
        -> std::expected<std::string, std::string>;

    [[nodiscard]] static auto generateTotp(std::span<const std::byte> seedBytes,
                                            std::optional<int64_t> unixSeconds = std::nullopt,
                                            int stepSeconds = DEFAULT_STEP_SECONDS,
                                            int digits = DEFAULT_DIGITS,
                                            OtpHashAlgorithm algorithm = OtpHashAlgorithm::Sha1)
        -> std::expected<std::string, std::string>;
    [[nodiscard]] static auto generateTotp(std::string_view seed, ...)
        -> std::expected<std::string, std::string>;
};
```

### The seed

`resolveSeedBytes` turns the seed the server sent into the bytes the HMAC runs on. It tries
three formats, in this order:

1. **Base32** — the format the system's OTP seeds use.
2. **Base64** — the fallback.
3. **The raw bytes of the string** — the last resort.

An empty seed gives an empty vector, and every `generate*` call then fails with
"Seed cannot be empty or invalid".

### HOTP and TOTP

`generateHotp` is the counter-based code — RFC 4226. `generateTotp` is the time-based one —
RFC 6238 — and counts the time in `stepSeconds` steps.

```cpp
// The code for the current moment.
const auto code = kf::crypto::OtpService::generateTotp(seed);
if (code) {
    packet.otpCode = *code;
}
```

The defaults are the RFC's: **6 digits, a 30-second step, SHA-1**. The server accepts
SHA-256 and SHA-512 as well — pass `OtpHashAlgorithm::Sha256` when it does.

The time can be pinned, which is what a test does:

```cpp
const auto code = kf::crypto::OtpService::generateTotp(seed, 1'700'000'000);
```

`generateTotp` takes the seed as a string or as the resolved bytes; the string form
resolves it for you.

## The client's key pair

```cpp
class ClientKeyManager {
public:
    ClientKeyManager();
    ~ClientKeyManager();
    ClientKeyManager(const ClientKeyManager&) = delete;
    ClientKeyManager& operator=(const ClientKeyManager&) = delete;

    auto generate() -> std::expected<void, std::string>;
    [[nodiscard]] auto getPublicKeyPem() const -> std::string;
    [[nodiscard]] auto decrypt(std::span<const std::byte> ciphertext)
        -> std::expected<std::vector<std::byte>, std::string>;
};
```

This is the **client's own** RSA key pair. The client sends the public key to the server,
and the server encrypts its answer with it — that is how the client gets the session
without the secret travelling back.

```cpp
kf::crypto::ClientKeyManager keys;
if (const auto generated = keys.generate(); !generated) {
    std::cerr << generated.error().message << "\n";
    return;
}

const std::string pem = keys.getPublicKeyPem();   // send this to the server
```

`generate()` creates a **2048-bit** RSA key pair. `getPublicKeyPem()` returns it in PEM
format, and `decrypt()` decrypts with the private key using **RSA-OAEP-SHA256**.

The class owns an OpenSSL key and is not copyable — it deletes its copy constructor.

## Encrypting with the server's public key

```cpp
class IRsaEncryptor {
public:
    virtual auto loadPublicKeyPem(std::string_view pem) -> std::expected<void, std::string> = 0;
    [[nodiscard]] virtual auto encrypt(std::span<const std::byte> plaintext)
        -> std::expected<std::vector<std::byte>, std::string> = 0;
};

class OpensslRsaEncryptor final : public IRsaEncryptor { /* ... */ };
```

```cpp
const auto keyResponse = http.get(config.publicKeyUrl, {});
if (!keyResponse) { /* ... */ }

kf::crypto::OpensslRsaEncryptor encryptor;
if (const auto loaded = encryptor.loadPublicKeyPem(keyResponse->body); !loaded) {
    std::cerr << loaded.error().message << "\n";
    return;
}

const auto envelope = encryptor.encrypt(payloadBytes);
if (envelope) {
    // *envelope is the encrypted body, base64-encoded for the JSON request
}
```

The encryption is **RSA-OAEP with SHA-256** for both the OAEP hash and MGF1 — that is what
the server's `CryptoService` expects.

`IRsaEncryptor` is the interface, `OpensslRsaEncryptor` the implementation. A test can
substitute its own.

## Decrypting the answer

```cpp
class AesGcmDecryptor {
public:
    [[nodiscard]] static auto decrypt(std::span<const std::byte> key,
                                      std::span<const std::byte> nonce,
                                      std::span<const std::byte> ciphertext,
                                      std::span<const std::byte> tag)
        -> std::expected<std::string, std::string>;
};
```

**AES-256-GCM.** The sizes are fixed and not checked for you:

| Argument | Size |
|---|---|
| `key` | 32 bytes |
| `nonce` | 12 bytes |
| `tag` | 16 bytes |
| `ciphertext` | anything |

The answer is the decrypted **text**.

## The subject of a JWT

```cpp
[[nodiscard]] auto extractSubject(std::string_view jwt) -> std::expected<long, std::string>;
```

Reads the `sub` claim — the id of the challenger the token was issued for. The claim may
be a number or a string that holds a number; anything else is an error.

```cpp
const auto subject = kf::crypto::extractSubject(jwt);
if (subject) {
    // *subject is the challenger's id
}
```

The token's payload is base64url — `base64UrlDecode` is what reads it.

## The handshake, end to end

The steps the API expects, in order. `kf::AuthClient::login` runs the whole
sequence (and `kf::Client::login` is the facade call); the primitives below are
what it uses. See [client.md](client.md).

1. `GET /auth/public-key` → the server's PEM public key.
2. `OpensslRsaEncryptor::loadPublicKeyPem` → the key.
3. `OpensslRsaEncryptor::encrypt` → the RSA-OAEP-SHA256 envelope of the JSON body.
4. `POST /auth/login` → the envelope, plus the AES key and nonce.
5. `AesGcmDecryptor::decrypt` → the session: the name, the JWT and the OTP seed.
6. `extractSubject` → the id the token belongs to.

**Never log the decrypted session.** It carries the JWT and the OTP seed.
