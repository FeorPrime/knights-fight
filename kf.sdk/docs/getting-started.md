# Getting started

## What you need

| | |
|---|---|
| CMake | 3.28 or newer (`cmake_minimum_required(VERSION 3.28)`) |
| A C++23 compiler | GCC 13+, Clang 16+, MSVC 19.34+ |
| OpenSSL | the system one — `find_package(OpenSSL REQUIRED)`, nothing is vendored |
| Network | only for the **first** configure: cpr and nlohmann-json are fetched |

## Building the library

```shell
cmake -S kf.sdk -B kf.sdk/build -DCMAKE_BUILD_TYPE=Release
cmake --build kf.sdk/build --parallel
```

The dependencies are fetched at configure time:

| Dependency | Version | Why |
|---|---|---|
| [cpr](https://github.com/libcpr/cpr) | 1.10.5 | the HTTP transport behind `CprHttpClient` and `CprEventStream` |
| [nlohmann-json](https://github.com/nlohmann/json) | v3.11.3 | the JSON the models are parsed from |

`cpr` uses the **system** libcurl by default. To point it at a bundled libcurl instead,
configure with `-DCPR_USE_SYSTEM_CURL=OFF`.

The library is built **static** (`libkf_sdk.a`), so its artifacts carry no runtime
dependency of their own. `cpr` is forced static with it — the SDK scopes `BUILD_SHARED_LIBS`
around the fetch and restores the caller's value right after, so a parent project that
builds shared libraries is unaffected.

Next to it the build produces the **C ABI** as a shared library — `libkf_sdk_c.dylib` on
macOS, `libkf_sdk_c.so` on Linux, `kf_sdk_c.dll` on Windows. That one is what a bot in
another language loads. See [c-abi.md](c-abi.md).

### The options

| Option | Default | What it does |
|---|---|---|
| `KF_SDK_BUILD_TESTS` | `ON` | builds the thirteen test executables. Set it to `OFF` when the SDK is a dependency of another project — the desktop client does exactly that |
| `KF_SDK_INSTALL` | `ON` when the SDK is the top-level project, `OFF` under `add_subdirectory` | generates the install rules and the exported CMake package |

## Linking it into your project

There are two ways: install the package and `find_package` it, or add the
sources as a subdirectory.

### The installed package

```shell
cmake -S kf.sdk -B kf.sdk/build -DCMAKE_BUILD_TYPE=Release -DCMAKE_INSTALL_PREFIX=/opt/kf-sdk
cmake --build kf.sdk/build --parallel
cmake --install kf.sdk/build
```

The prefix then holds the headers, `libkf_sdk.a`, `libkf_sdk_c` and the package
config (`lib/cmake/kf.sdk/`), plus the configs of cpr and nlohmann-json that the
package depends on.

```cmake
find_package(kf.sdk REQUIRED)            # -DCMAKE_PREFIX_PATH=/opt/kf-sdk

add_executable(my_bot src/main.cpp)
target_link_libraries(my_bot PRIVATE kf::sdk)      # the C++ library
# target_link_libraries(my_bot PRIVATE kf::sdk_c)  # the C ABI shared library
```

`kf.sdk/tests/consumer/` is a project that does exactly this — it is the proof
that the export works:

```shell
cmake -S kf.sdk/tests/consumer -B kf.sdk/build/consumer -DCMAKE_PREFIX_PATH=/opt/kf-sdk
cmake --build kf.sdk/build/consumer && ./kf.sdk/build/consumer/kf_sdk_consumer
```

The package needs the system libcurl configuration (`CPR_USE_SYSTEM_CURL=ON`,
the default). With a bundled cURL, cpr cannot be exported, and the package's
config stops with a message that says so — use `add_subdirectory` then.

### As a subdirectory

The SDK is a CMake target. Add it as a subdirectory and link `kf_sdk`:

```cmake
add_subdirectory(path/to/kf.sdk ${CMAKE_CURRENT_BINARY_DIR}/kf_sdk_build)

add_executable(my_bot src/main.cpp)
target_link_libraries(my_bot PRIVATE kf_sdk)
```

That is all you need: `kf_sdk` carries its own include directory and its public
dependencies (`nlohmann_json::nlohmann_json` and `OpenSSL::Crypto`) with it.

**When you add the SDK to a project that also uses cpr**, link `kf_sdk` **before**
`cpr::cpr` in the `target_link_libraries` call. The order decides whether the archive
reaches the link line once or twice — see the comment in `kf.client/CMakeLists.txt`.

### The headers

```cpp
#include "kf/sdk/Error.hpp"        // kf::Error, kf::Result<T>, kf::ErrorCode
#include "kf/sdk/Config.hpp"       // kf::Config
#include "kf/sdk/Enums.hpp"        // kf::Command, kf::Direction, ...
#include "kf/sdk/Models.hpp"       // kf::MatchState, kf::MatchEventFrame, ...
#include "kf/sdk/UdpPacket.hpp"    // kf::UdpPacket
#include "kf/sdk/crypto/OtpService.h"
#include "kf/sdk/http/IHttpClient.hpp"
#include "kf/sdk/c/kf_sdk.h"       // the C ABI, for a bot in another language
```

`#include <kf/sdk/Models.hpp>` pulls in nlohmann-json, and
`#include <kf/sdk/crypto/ClientKeyManager.h>` pulls in OpenSSL's headers. Both come with
the target.

## The ports

| Port | Protocol | What |
|---|---|---|
| 5000 | HTTP | the API in development (`dotnet run --project kf.api/kf.api.csproj`) |
| 5050 | UDP | the game command protocol — the containerised API |
| 5051 | UDP | the game command protocol — a **locally started** API, because a UDP port has one global namespace |

HTTP never runs on 5050, and 5051 is not a port the SDK chooses for you: `kf::Config`
defaults to `5050`, so point it at `5051` yourself when you run the API locally. See
[configuration.md](configuration.md).

## The first call

The smallest useful program: read the state of a match.

```cpp
#include "kf/sdk/Config.hpp"
#include "kf/sdk/Models.hpp"
#include "kf/sdk/http/CprHttpClient.hpp"

#include <iostream>

int main() {
    const kf::Config config;                       // http://localhost:5000/api
    kf::http::CprHttpClient http;

    // The empty second argument is the bearer token. The default argument for
    // it lives on IHttpClient, not on CprHttpClient - see http.md.
    const auto response = http.get(config.matchStateUrlFor("match-id"), {});
    if (!response) {
        std::cerr << "no state: " << response.error().message << "\n";
        return 1;
    }

    const auto state = kf::parseMatchStateText(response->body);
    if (!state) {
        std::cerr << "bad state: " << state.error().message << "\n";
        return 1;
    }

    std::cout << "turn " << state->turnNumber
              << ", " << state->fighter1.name << " vs " << state->fighter2.name << "\n";
}
```

Three things to notice:

- The transport answers with `kf::Result<HttpResponse>`; the parsing answers with
  `kf::Result<MatchState>`. Nothing throws.
- The URL comes from the configuration, and the `{id}` placeholder is filled by
  `matchStateUrlFor`.
- The SDK prints nothing. The program above prints; the SDK does not.

## The tests

The tests are standalone executables, each with its own `main()`. **None is registered with
CTest**, so `ctest` finds nothing — run them directly:

```shell
./kf.sdk/build/test_sdk       # the configuration and the error vocabulary
./kf.sdk/build/test_enums     # the vocabulary of the wire format
./kf.sdk/build/test_models    # the models and the parsing
./kf.sdk/build/test_otp       # Base32, Base64 and the RFC 4226 / RFC 6238 vectors
./kf.sdk/build/test_sse       # the SSE frame parser and the stream outcome
./kf.sdk/build/test_cabi      # the C ABI, called the way a foreign language calls it
./kf.sdk/build/test_udp       # the packet and the UDP transport
./kf.sdk/build/test_auth      # the public key, the envelope and the session
./kf.sdk/build/test_lobby     # the long poll, ready/unready and the queue
./kf.sdk/build/test_match     # the state endpoint and the stream's factory
./kf.sdk/build/test_stream    # the frames, poll, callback and the end
./kf.sdk/build/test_command   # the packet, the TOTP and the send
./kf.sdk/build/test_client    # the facade - the session and the commands
```

They use a counting `check` helper and **not** `assert`: a release build defines `NDEBUG`,
and `assert` would compile the whole file away, so the executable would report success while
testing nothing.

When the SDK is a dependency of another project, the tests are not built at all — that is
what `KF_SDK_BUILD_TESTS=OFF` is for.

## Where to go next

- [configuration.md](configuration.md) — where the API lives
- [errors.md](errors.md) — how failures are reported
- [protocol.md](protocol.md) — the vocabulary and the models
- [crypto.md](crypto.md) — the handshake's primitives
- [http.md](http.md) — the transport and the event stream
- [udp.md](udp.md) — the command packet
- [c-abi.md](c-abi.md) — the shared library for a bot in another language
