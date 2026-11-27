# kf.client

C++23 desktop client for KnightFight.

This is the **only** component that implements the full encrypted auth flow: it generates an RSA keypair, encrypts payloads with the server's public key, decrypts the returned JWT + OTP seed, and validates a TOTP code. The web UI deliberately does none of this — it calls anonymous endpoints only.

## Requirements

- A C++23 compiler, CMake ≥ 3.28 (`CMakeLists.txt` asks for it), and any generator CMake supports — the project itself is platform-neutral (`if(MSVC) /W4 … else() -Wall -Wextra -Wpedantic`).
- `cpr` 1.10.5 and `nlohmann_json` 3.11.3 are fetched by the **kf.sdk** project (`kf.sdk/cmake/FetchDeps.cmake`), which the client pulls in with `add_subdirectory`, so **network is needed for the first configure** (`git clone` of both). The client has no fetch of its own — fetching the same content twice in one build is a CMake error. OpenSSL is a hard dependency of this project (`find_package(OpenSSL REQUIRED)` runs before the SDK is added).
- cURL comes from the host by default (`set(CPR_USE_SYSTEM_CURL ON)`), which on Linux means the `-dev` packages must be installed. Override it with **`-DCPR_USE_SYSTEM_CURL=OFF`** to have cpr build its own cURL instead — then only OpenSSL headers/libs are needed (see the WSL section).

### Windows (MSVC + vcpkg)

```shell
vcpkg install curl openssl nlohmann-json
```

cpr and nlohmann/json come from the SDK's `cmake/FetchDeps.cmake`, not from vcpkg — `curl` and `openssl` are the two the configure step actually resolves through the toolchain file.

The vcpkg toolchain file is what makes `find_package(OpenSSL)` and `find_package(CURL)` resolve, so pass it on the configure line:

```shell
cmake -S . -B build-win -DCMAKE_TOOLCHAIN_FILE=<vcpkg>/scripts/buildsystems/vcpkg.cmake
cmake --build build-win --config Debug --parallel 2
cmake --build build-win --config Release --parallel 2
```

may be you will need another build command (check path to compiler! probably you have another version! check path to vcpkg!):

```shell
cmake -S . -B build-msvc -DCMAKE_CXX_COMPILER="C:\Program Files\Microsoft Visual Studio\18\Community\VC\Tools\MSVC\14.51.36231\bin\Hostx64\x64\cl.exe" -DCMAKE_TOOLCHAIN_FILE="C:\vcpkg\scripts\buildsystems\vcpkg.cmake" -DOPENSSL_ROOT_DIR="C:\vcpkg\installed\x64-windows\bin"
```

Keep `--parallel` at 2 on this machine: at 8 the MSVC compiler runs out of heap (`C1060`) while building the in-tree cpr/OpenSSL sources.

The default generator here is Visual Studio (multi-config), so the binaries land under `build-win\Debug\`:

```
build-win\Debug\kf_client.exe  test_otp.exe  test_udp.exe  test_config.exe
```

**The one Windows-only trap: two different cpr builds are on disk at once.** The project builds cpr itself, so its headers, its import library and its `cpr.dll` all come from one source tree (`build-win\_deps\cpr-build\cpr\<Config>\`). vcpkg is a second supplier of the same name: its post-link step (`z-applocal`) copies *its* `cpr.dll` next to `kf_client.exe`, and the Windows loader — which resolves imports by base name, looking beside the executable first — opens that one instead. Two independent builds of a C++ library do not agree on their export tables, so names our own objects promised (cpr's `Parameters(std::initializer_list<Parameter>)` constructor, declared in `parameters.h` and defined in cpr's `parameters.cpp`, instantiated from our translation units) can be absent from the DLL the loader actually opened: the link succeeds against `cpr.lib`, and the image dies before `main()` with `0xC0000139` (`STATUS_ENTRYPOINT_NOT_FOUND`, Win32 error 127 "import not found in the export section") — writing nothing and exiting `-1073741511`. Debug escaped by luck: the optimiser keeps that reference in Release and Debug's codegen happened to ask only for names vcpkg's table also had, which is why one configuration ran and the other one never did.

`CMakeLists.txt` fixes that for every configuration with a post-link step, `cmake/AlignCprRuntime.cmake`: after applocal has had its turn, it overwrites the `cpr.dll` beside the executable with the one this project built, so headers, import library and DLL are the same build. vcpkg's `cpr` package is not needed here for that reason — installing it is now harmless, but it is what puts a second `cpr.dll` in the loader's reach.

**Since the client took the SDK, that step does nothing on purpose.** The SDK's fetch forces a *static* cpr (`BUILD_SHARED_LIBS OFF`), so `kf_client.exe` links cpr into itself and imports no `cpr.dll` at all — there is nothing to align, and a `cpr.dll` left on disk by an earlier shared build must not be copied next to an executable that imports no cpr. The step therefore checks how cpr was built and returns without touching anything unless it was built shared. **The Windows build has not been re-run since the client moved to the SDK**, so treat the Windows configuration as unverified here: what the sources say is that the client now needs the **libcurl** runtime (and OpenSSL's) beside the executable, not cpr's.

Cross-check it with `dumpbin /IMPORTS kf_client.exe` against `dumpbin /EXPORTS` of the `cpr.dll` that sits next to the executable (`/HEADERS` prints the build id, and a name in the first list but not in the second is a broken import). A mismatch between that DLL and `build-win\_deps\cpr-build\cpr\<Config>\cpr.dll` — compare their SHA-256 — is the same defect seen from the other side.

Also note that the incremental link (`/INCREMENTAL /ILK:"kf_client.dir\Debug\kf_client.ilk"`) keeps the previous import table, so an obsolete-but-unresolvable import survives until you force a full link: delete the `.ilk` (or the `.exe`) and rebuild, or configure a fresh tree. Without that, a correct source fix can look like it changed nothing.

`cmake-build-debug-visual-studio\`, `out\build\x64-Debug\` and `build\` are earlier build directories of the same configuration; any of them can be reused instead of a new one.

### Linux (GCC or Clang + Ninja)

```shell
sudo apt install libcurl4-openssl-dev libssl-dev   # headers + libs for the default system-curl path
cmake -S . -B build -G Ninja
cmake --build build --parallel 8
```

Single-config, so the binaries are `build/kf_client`, `build/test_otp`, …

### WSL / minimal Linux without `-dev` packages

WSL's base image has the runtime libraries (`libcurl.so.4`, `libssl.so.3`, `libz.so`) and `cmake`/`gcc`/`ninja`/`git`, but **not the development headers**, and there is usually no passwordless `sudo`. Two ways out:

- Unpack the matching `-dev` package into a private prefix — no root needed. The Ubuntu pool is keyed by *source* package, so the paths are `pool/main/c/curl`, `main/o/openssl`, `main/z/zlib` (guessing `main/l/libssl-dev` 404s), and Ubuntu 24.04 puts the headers in the multiarch dir: `<prefix>/usr/include/x86_64-linux-gnu/curl/curl.h`, not `<prefix>/usr/include/curl/`.

  ```shell
  curl -sLO http://archive.ubuntu.com/ubuntu/pool/main/c/curl/libcurl4-openssl-dev_8.5.0-2ubuntu10.16_amd64.deb
  dpkg -x libcurl4-openssl-dev_*.deb /tmp/kfdev     # also ships curl-config + .pc files
  ```

  Then point CMake at it:

  ```shell
  cmake -S . -B build -G Ninja \
    -DCMAKE_CXX_COMPILER=g++-14 \
    -DCMAKE_CXX_FLAGS="-isystem /tmp/kfdev/usr/include -isystem /tmp/kfdev/usr/include/x86_64-linux-gnu" \
    -DOPENSSL_INCLUDE_DIR=/tmp/kfdev/usr/include \
    -DOPENSSL_SSL_LIBRARY=/usr/lib/x86_64-linux-gnu/libssl.so.3 \
    -DOPENSSL_CRYPTO_LIBRARY=/usr/lib/x86_64-linux-gnu/libcrypto.so.3 \
    -DCURL_INCLUDE_DIR=/tmp/kfdev/usr/include/x86_64-linux-gnu/curl \
    -DCURL_LIBRARY=/usr/lib/x86_64-linux-gnu/libcurl.so.4
  ```

- Or let cpr build its own cURL (`-DCPR_USE_SYSTEM_CURL=OFF`) and supply only OpenSSL headers. That fetched cURL is built from **C** sources, so repeat the include paths in `-DCMAKE_C_FLAGS` — with only `CMAKE_CXX_FLAGS` set, the bundled cURL fails on `openssl/opensslconf.h: No such file or directory`:

  ```shell
  cmake -S . -B build -G Ninja \
    -DCMAKE_CXX_FLAGS="-isystem /tmp/kfdev/usr/include -isystem /tmp/kfdev/usr/include/x86_64-linux-gnu" \
    -DCMAKE_C_FLAGS="-isystem /tmp/kfdev/usr/include -isystem /tmp/kfdev/usr/include/x86_64-linux-gnu" \
    -DOPENSSL_INCLUDE_DIR=/tmp/kfdev/usr/include \
    -DOPENSSL_SSL_LIBRARY=/usr/lib/x86_64-linux-gnu/libssl.so.3 \
    -DOPENSSL_CRYPTO_LIBRARY=/usr/lib/x86_64-linux-gnu/libcrypto.so.3 \
    -DCPR_USE_SYSTEM_CURL=OFF
  ```

**Do not carry the Windows `PATH` into a WSL build.** WSL appends the Windows `PATH` by default, and if it contains a vcpkg tree (`…\installed\x64-windows\{lib,bin,include}` is commonly on it), CMake resolves `find_package(CURL)` to the **Windows** `CURLConfig.cmake` — configure then reports `Found CURL: …/x64-windows/share/curl/CURLConfig.cmake` and the Linux link line gets `…\debug\bin\libcurl-d.dll`, which `ld` rejects with `file format not recognized`. Strip the `/mnt/...` entries from `PATH` (or pass `-DCURL_FOUND=TRUE` with the system `CURL_INCLUDE_DIR`/`CURL_LIBRARY`) and the same configure picks the native library.

Both builds run: `build/kf_client --help` (native) and `build-win/Debug/kf_client.exe --help` (MSVC) print the usage and exit 0, and `test_otp`/`test_config` pass. Building `--config Release` gives the same output from `build-win/Release/kf_client.exe`. (The post-link step in `CMakeLists.txt` used to keep the two configurations loading the same cpr; with the SDK's static cpr it no longer has anything to align.) Keep the two in sync if you change one of them.

Seven executables are produced:

| Binary | Purpose |
|---|---|
| `build/kf_client` | The client itself |
| `build/test_otp` | Base32 round-trip and the RFC 4226 / RFC 6238 test vectors |
| `build/test_udp` | UDP packet serialization, OTP resolution, and command validation tests |
| `build/test_config` | Configuration layering: argument keys, configuration file, defaults, and value validation |
| `build/test_board` | The text board: the grid, the fighters, the bonuses, and the bounds |
| `build/test_sse` | The SSE frame parser: the frames, the comments, and the broken ones |
| `build/test_match` | The match service: the endpoint templates, the state, and the frames |

The match models themselves live in the **kf.sdk** library now, so their test
belongs to it: `kf.sdk/build/test_models`.

## Usage

```shell
./build/kf_client <command> [options/arguments]
```

### Commands

- `create [challenger_name] [secret] [image_file]` — Register a challenger, optionally with an avatar (defaults: `Examinator`, `s3cret`)
- `avatar <challenger_name> <secret> <image_file>` — Replace a challenger's avatar (PNG or JPG)
- `login [challenger_name] [secret]` — Authenticate, decrypt JWT, and exercise `/test/auth` & `/test/otp`
- `ready <challenger_name> <secret|jwt> [true|false]` — Set the challenger's ready status in the lobby (JWT protected). The server holds the request until an opponent shows up (up to 60 s) and answers with the match id, or with `408` when nobody opposed in time.
- `lobby` (alias `lobby-status`) — Show the current lobby status and fighters
- `match <match_id>` — Show a match's board, fighters, and hit points once
- `watch <match_id>` — Follow a match's event stream and redraw the board on every frame (Ctrl-C stops it)
- `play <challenger_name> <secret>` — Join the lobby and play: the board is redrawn live while `move`, `hit_main`, `hit_off`, `turn left` and `turn right` are sent to the match
- `send-cmd <challenger_name> <secret|otp_seed> <command> [--host <host>] [--port <port>] [--seq <number>]` (aliases `cmd`, `udp`) — Send a game command UDP packet to the game server (UDP port 5050 by default — 5051 for a locally started API)
- `--help` — Print the commands, the game-command grammar, and every configuration key

### `create` — register a challenger

```shell
./build/kf_client create Alice s3cret
```

Fetches the server's public key, encrypts the name and secret with it (RSA-OAEP-SHA256), and posts the sealed envelope to `POST /api/challenger`. The secret is hashed with SHA3-512 server-side before storage; it is never stored in the clear.

### `login` — authenticate and exercise the protected endpoints

```shell
./build/kf_client login Alice s3cret
```

1. Generates a client RSA keypair
2. Posts an encrypted login envelope to `POST /api/Auth/login`
3. Decrypts the response with the client private key, yielding a JWT and an OTP seed
4. Calls `GET /api/test/auth` with `Authorization: Bearer <jwt>`
5. Generates a TOTP code from the seed and calls `GET /api/test/otp`

### `send-cmd` (aliases: `cmd`, `udp`) — send game command UDP packet

```shell
# Authenticate with secret and send command:
./build/kf_client send-cmd Alice s3cret "hit_main"

# Send directly with known Base32 OTP seed or 6-digit OTP code:
./build/kf_client send-cmd Alice JBSWY3DPEHPK3PXP "turn right" --port 5050

# Custom sequence number and target host:
./build/kf_client send-cmd Alice s3cret "move" --host 127.0.0.1 --port 5050 --seq 42
```

Supported standard game commands (case-insensitive):
- `move`
- `turn left`, `turn right`
- `hit_main`, `hit_off`

### `match` and `watch` — show and follow a match

```shell
# The board, the two fighters, and their hit points, once:
./build/kf_client match 6f1c2f0e-1a2b-4c3d-8e9f-0a1b2c3d4e5f

# The event stream: every turn is printed and the board is redrawn. Ctrl-C stops it.
./build/kf_client watch 6f1c2f0e-1a2b-4c3d-8e9f-0a1b2c3d4e5f
```

`match` reads `GET /api/match/{id}/state`; `watch` subscribes to `GET /api/match/{id}/stream`. A match id that does not exist is reported — `watch` prints that there is no such match and exits with a non-zero code.

### `play` — join the lobby and play from an interactive prompt

```shell
./build/kf_client play Alice s3cret
```

1. Logs in and keeps the OTP seed the login hands out — the game commands are signed with it
2. Presses *ready*: `POST /api/lobby` waits for an opponent (up to 60 s) and answers with the match id
3. Subscribes to `GET /api/match/{id}/stream` and redraws the board on every frame — the board comes first, the events of the turn below it (`watch` prints them the other way round: the events first, the board under them)
4. Sends every typed command to the match over the UDP game protocol — the same socket and the same packet format as `send-cmd`

Those commands travel over UDP while the board comes from the HTTP event stream, so against a locally started API the board still updates while the commands go nowhere — the development API listens on UDP **5051**, not 5050. Point the client at it with `--udp-port 5051` (or the `udp-port` key, or `KF_CLIENT_UDP_PORT`).

The prompt understands `move`, `hit_main`, `hit_off`, `turn left`, `turn right` — the game commands are matched by the client's own grammar, so the case and the spaces around them do not matter — plus `state` (redraw the board), `events` (list the events of the match), `help` and `quit`. `quit` — and the end of the input — ends the session.

A stream that ends badly is reported and the command exits with a non-zero code: `There is no match with that id.` for a `404`, `The stream ended (HTTP n).` for any other status, and `The stream ended: <reason>.` when the connection itself failed — a refused connection, or a stream that was reset in the middle. A response that carries both a status and a transport error is reported by the transport error alone: the error replaces the status, so only `The stream ended: <reason>.` is printed. A stream that was reset after its headers arrived still carries the status `200`, and it is the transport error that says that it never finished.

The command needs the challenger's **secret**, not a JWT: the OTP seed that signs the game commands is only handed out by a login. A challenger that is already in a live match is refused with `409`, and a wait that runs out without an opponent answers `408` — both are reported with the message the lobby sent.

## Configuration

The endpoints and the UDP target are resolved at startup by `cfg::ConfigLoader` (`src/cfg/ConfigLoader.cpp`) and handed to the services as a filled `cfg::AppConfig`. The defaults in `include/cfg/AppConfig.h` are the local development addresses; anything else is reached through one of four layers, highest precedence first:

1. **Argument keys** — `--<key> <value>` or `--<key>=<value>`, accepted anywhere in the command line, before or after the command. The keys a command owns itself (`--host`, `--port`, `--seq`) are untouched.
2. **Environment** — `KF_CLIENT_<KEY>`, the key upper-cased with `-` replaced by `_` (`KF_CLIENT_BASE_URL`, `KF_CLIENT_UDP_PORT`, `KF_CLIENT_CONFIG`).
3. **Configuration file** — a flat JSON object of the same keys, read from `--config <file>`, from `KF_CLIENT_CONFIG`, or from `kf_client.config.json` in the working directory. The implicit file is skipped silently when absent; an explicit path that cannot be read is an error.
4. **Defaults** — `http://localhost:5000/api` and UDP `127.0.0.1:5050` (5050 is the container/production UDP port; a locally started API uses 5051).

| Key | Default value / path under `base-url` |
|---|---|
| `base-url` | `http://localhost:5000/api` — the root every endpoint below is derived from |
| `public-key-url` | `/auth/public-key` |
| `create-challenger-url` | `/challenger` |
| `login-url` | `/auth/login` |
| `test-url` | `/test/auth` |
| `test-otp-url` | `/test/otp` |
| `lobby-url` | `/lobby` |
| `lobby-status-url` | `/lobby/status` |
| `challenger-avatar-url` | `/challenger/{id}/avatar` — the literal `{id}` is where the client substitutes the challenger id |
| `match-state-url` | `/match/{id}/state` — the literal `{id}` is where the client substitutes the match id |
| `match-stream-url` | `/match/{id}/stream` — the literal `{id}` is where the client substitutes the match id |
| `udp-host` | `127.0.0.1` |
| `udp-port` | `5050` (1–65535) — the container/production port; a locally started API uses 5051 |
| `config` | Configuration file path — given through arguments or the environment; a `config` entry inside the file itself is ignored |

```shell
# Point the whole client at a deployment:
./build/kf_client login Alice s3cret --base-url https://knightfight.example/api

# Move one endpoint and the UDP target, leaving the rest on the new base:
./build/kf_client login Alice s3cret --base-url https://knightfight.example/api --test-url https://knightfight.example/health
KF_CLIENT_UDP_PORT=6001 ./build/kf_client send-cmd Alice s3cret "hit_main"

# A file the whole team shares:
# (5051 is the UDP port of a locally started API)
cat > kf_client.config.json <<'JSON'
{
  "base-url": "http://10.0.0.2:5000/api",
  "udp-port": 5051
}
JSON
./build/kf_client lobby --config ./kf_client.config.json
```

An endpoint key given literally always wins over `base-url` derivation. Unknown keys, empty values, and a non-numeric or out-of-range `udp-port` are reported (`Error: …`, exit code 1) rather than silently ignored — the full key list is printed by `--help` too.

Note the HTTP API listens on **5000** in development; HTTP never runs on 5050 or 5051. The UDP game protocol port is **5050** for the container/production API and **5051** for the development one — `dotnet run` starts the API in the Development environment, so against a locally started API the client must be told: `--udp-port 5051`, the `udp-port` key, or `KF_CLIENT_UDP_PORT`.

## Tests

```shell
./build/test_config
./build/test_otp
./build/test_udp
./build/test_board
./build/test_sse
./build/test_match
```

The six files under `tests/` are standalone executables with their own `main()`; none is registered with CTest — there is no `enable_testing()` or `add_test()` in `CMakeLists.txt`, so `ctest` finds nothing. Run them directly. They use a counting `check` helper and not `assert`: a release build defines `NDEBUG`, and `assert` would compile the whole file away, so the executable would report success while testing nothing. The SDK's own tests (`kf.sdk/build/test_sdk`, `test_enums`, `test_models`) are separate executables in the SDK's build directory — the client does not build them.

## Layout

```
include/          # public headers — cfg, crypto, game, http, models, services, udp, cli
src/
├── cfg/          # AppConfig defaults and the layered configuration loader
├── cli/          # the command line front end
├── crypto/       # OpenSSL RSA encryptor, AES-GCM decryptor, Base32/Base64, OTP, key manager
├── game/         # the text board renderer
├── http/         # cpr-backed HTTP client behind an interface, plus the SSE client and its frame parser
├── services/     # AuthService, ChallengerService, KeyService, AvatarService, UdpCommandService, MatchService
├── udp/          # the UDP game-protocol client
└── models/       # the request/response models of the auth and challenger endpoints
tests/            # test_config.cpp, test_otp.cpp, test_udp.cpp, test_board.cpp, test_sse.cpp, test_match.cpp
```

The HTTP client sits behind `http::IHttpClient` and the UDP client behind `udp::IUdpClient`, so the services can be exercised without a live server. The protocol — the match models, the UDP packet, the error vocabulary — belongs to the **kf.sdk** library next door, which the client links; the client keeps the CLI, the configuration, the board and the avatar upload.

## Known issues

- **Fixed: `kf_client.exe` was unstartable on Windows** (it wrote nothing and exited `0xC0000139` / `-1073741511`, also with `--help`, in the Ninja `build\`, the VS `out\build\x64-Debug\`, `cmake-build-debug-visual-studio\` and a fresh `build-win\`). The source was never at fault: two unrelated cpr builds coexist on Windows, and vcpkg's post-link step put its own `cpr.dll` beside the executable — the loader resolves by base name and opens that one, whose export table is missing names our objects demanded (cpr's `Parameters(std::initializer_list<Parameter>)` constructor, demanded in Release, which Debug's codegen happened not to ask for: one configuration ran, the other did not). `cmake/AlignCprRuntime.cmake`, run as a post-link step from `CMakeLists.txt`, puts the cpr this project built back there; `src/cli/CliApp.cpp` is unchanged. The incremental link kept the old import table while an earlier source-level attempt was being tested, so that attempt looked like it changed nothing until the `.ilk` was dropped — see the "Windows (MSVC + vcpkg)" section. **Since the client took the SDK, the client links a static cpr and imports no `cpr.dll`**, so the step has nothing to align and does nothing; the Windows build has not been re-run since, so the Windows configuration is unverified here.
- **Unverified on Windows: the client's cpr is static now.** The SDK's fetch forces `BUILD_SHARED_LIBS OFF`, so cpr is linked into `kf_client.exe` and the executable imports `libcurl` (and OpenSSL) instead of `cpr.dll`. cpr's public headers include `<curl/curl.h>`, and libcurl's `curl.h` keys its import/export decoration on **`CURL_STATICLIB`** — `#ifdef CURL_STATICLIB` leaves `CURL_EXTERN` empty, and on `_WIN32` without it `CURL_EXTERN` becomes `__declspec(dllimport)`. cpr 1.10.5 never defines `CURL_STATICLIB` (`grep -rn CURL_STATICLIB cpr-src/` → no match), so cpr's headers leave `CURL_EXTERN` as `dllimport`. With a *dynamic* libcurl (vcpkg's default triplet) that is right; with a *static* libcurl (vcpkg's `x64-windows-static` triplet) the same headers ask for `dllimport` symbols that the static library does not export, and the link would fail. The client's fetch uses `CPR_USE_SYSTEM_CURL=ON`, so the libcurl is whatever `find_package(CURL)` resolves — on this machine the system libcurl, a shared one. Nothing in this repository pins the Windows triplet, so the static-libcurl case is a risk nobody has exercised yet.
- **Windows warnings that `/W4` keeps loud:** `C4996` on `getenv` in `src/cfg/ConfigLoader.cpp:95`, `C4244` narrowing `__int64`→`long` inside `std::expected<long, std::string>` instantiated from `src/crypto/JwtPayload.cpp:30`, and `C4101` unreferenced local in `src/cli/CliApp.cpp:425`. They are not fatal and the link succeeds; treat them as separate clean-up work, not as the startup defect above.
- **Fixed: `test_udp` depended on the wall clock.** `services::UdpCommandService::createPacket` generates the TOTP from the current time and ignores the packet timestamp it is handed, so the old test asserted the RFC 4226 code for T = 59 s on the packet and failed once the clock left that step — nobody saw it, because the release build defined `NDEBUG` and the assertion was compiled away. The test now checks the code of the seed at T = 59 s on its own (a fixed value) and the code of the packet against the current 30-second step, so it is deterministic again. The service still reads the clock: a packet is signed for the moment it is created.
