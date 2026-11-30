# Errors

Every public call that can fail answers with the SDK's error type, so a caller always knows
whether it got a value or a reason — and the reason is machine-readable, not only a message.

```cpp
#include "kf/sdk/Error.hpp"
```

## The three pieces

```cpp
enum class ErrorCode {
    Ok = 0,
    Transport,        // the connection itself failed
    HttpStatus,       // the server answered with a status nobody expected
    Crypto,           // encryption, decryption or hashing failed
    Protocol,         // a payload did not match the expected shape
    Timeout,          // the server held the request past the wait
    Conflict,         // 409 - the challenger is already in a live match
    Unauthorised,     // 401 / 403
    NotFound,         // 404
    OutOfMemory,      // the SDK could not allocate
};

struct Error {
    ErrorCode code{ErrorCode::Ok};
    int httpStatus{0};
    std::string message;
};

template <class T>
using Result = std::expected<T, Error>;
```

`ErrorCode::OutOfMemory` was appended last, so the numbers of the codes above it do not
move — a value that was written down stays valid.

## Reading a failure

```cpp
const auto response = http.get(url, {});
if (!response) {
    // response.error() is the Error
    report(response.error().code, response.error().httpStatus, response.error().message);
    return;
}
// response->status, response->body
```

`std::expected` gives you the whole vocabulary: `has_value()`, `value()`, `error()`,
`operator*`, `operator->`. The SDK uses it the same way everywhere.

Two ways to write the check, both idiomatic:

```cpp
if (!response) { /* ... */ }

const auto& body = response ? response->body : std::string{};
```

## The message is safe to log

`Error::message` is human-readable and **never carries a secret, a seed, a JWT or a
decrypted payload**. That is a promise of the SDK, not a convention of the caller: when the
SDK reports a protocol error, the message names the field that did not fit — never the
payload itself.

```cpp
// The message names the field:
"The match state has no 'fighter1'."

// It does not carry the body:
std::string(2000, 'x')   // never appears in an Error::message
```

## Building an error

```cpp
[[nodiscard]] inline auto makeError(ErrorCode code, std::string message, int httpStatus = 0)
    -> Error;
```

The HTTP status is optional — it is `0` when the failure happened before the server
answered.

```cpp
return std::unexpected(makeError(ErrorCode::Transport, "the connection was refused"));
return std::unexpected(makeError(ErrorCode::HttpStatus, "the server answered 503", 503));
```

## Mapping an HTTP status onto a code

```cpp
[[nodiscard]] constexpr auto errorCodeForStatus(int status) -> ErrorCode;
```

| Status | Code |
|---|---|
| 401, 403 | `Unauthorised` |
| 404 | `NotFound` |
| 408 | `Timeout` |
| 409 | `Conflict` |
| anything else | `HttpStatus` |

### The gotcha: a 2xx is not a success here

`errorCodeForStatus(200)` answers `HttpStatus`, because the function only knows about the
statuses that are *failures*. **Check for success before you map:**

```cpp
if (response->status < 200 || response->status >= 300) {
    return std::unexpected(makeError(errorCodeForStatus(response->status),
                                     "the server answered " + std::to_string(response->status),
                                     response->status));
}
```

Mapping a 200 would report a successful call as a failure.

## The exception boundary

**No exception crosses a public boundary.** The implementation may throw internally; the
boundary catches and converts:

```cpp
catch (const std::bad_alloc&)  -> ErrorCode::OutOfMemory
catch (...)                    -> ErrorCode::Protocol
```

An allocation failure is not a protocol error, which is why `OutOfMemory` exists.

## The one inconsistency: the crypto primitives

The crypto primitives predate the error vocabulary and report a **plain message** instead:

```cpp
// kf/sdk/crypto/OtpService.h
[[nodiscard]] static auto generateTotp(std::string_view seed, ...)
    -> std::expected<std::string, std::string>;      // a string, not a kf::Error
```

The same holds for `base32Decode`, `base64Decode`, `base64UrlDecode`, `ClientKeyManager`,
`OpensslRsaEncryptor`, `AesGcmDecryptor` and `extractSubject`.

So a crypto failure gives you the reason but not the machine-readable code:

```cpp
const auto code = kf::crypto::OtpService::generateTotp(seed);
if (!code) {
    std::cerr << code.error() << "\n";   // the message itself
}
```

Everything that speaks HTTP or parses a payload uses `kf::Result<T>`. The gap is listed in
[status.md](status.md).

## The same vocabulary in the C ABI

The C ABI reports the same codes — one for one — in `kf_sdk_status`, and it fills a
`kf_sdk_error` instead of an `Error`:

```c
typedef struct {
    kf_sdk_status code;
    int          http_status;
    char         message[256];
} kf_sdk_error;
```

| The C ABI | The C++ code |
|---|---|
| `KF_SDK_OK` | `Ok` |
| `KF_SDK_ERR_TRANSPORT` | `Transport` |
| `KF_SDK_ERR_HTTP_STATUS` | `HttpStatus` |
| `KF_SDK_ERR_CRYPTO` | `Crypto` |
| `KF_SDK_ERR_PROTOCOL` | `Protocol` |
| `KF_SDK_ERR_TIMEOUT` | `Timeout` |
| `KF_SDK_ERR_CONFLICT` | `Conflict` |
| `KF_SDK_ERR_UNAUTHORISED` | `Unauthorised` |
| `KF_SDK_ERR_NOT_FOUND` | `NotFound` |
| `KF_SDK_ERR_OUT_OF_MEMORY` | `OutOfMemory` |

The promise about the message holds there too: it never carries a secret, a seed or a
JWT. See [c-abi.md](c-abi.md).
