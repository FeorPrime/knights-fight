# The C ABI

For 4FFA, use `kf_sdk_client_4ffa_join` to enter or leave the queue and `kf_sdk_client_match_roster_json` to read the full state. Release the returned UTF-8 buffer with `kf_sdk_match_roster_json_free`. Existing match structs and typed streams retain the two-fighter contract; roster-aware replay and SSE are available over HTTP with `roster=1`.

The C ABI is the seam between the SDK and a bot that is not written in C++. A bot in
Python, C#, Rust or Go loads one shared library and talks to it through plain C — fixed
buffers, fixed layouts, no C++ type and no exception on the boundary.

```c
#include "kf/sdk/c/kf_sdk.h"
```

Two headers, both under `kf.sdk/include/kf/sdk/c/`:

| Header | What it holds |
|---|---|
| `kf_sdk_types.h` | the status codes, the error, the config, the session and the plain structs |
| `kf_sdk.h` | the functions |

## Building it

The ABI is a second CMake target next to the static core:

```shell
cmake -S kf.sdk -B kf.sdk/build -DCMAKE_BUILD_TYPE=Release
cmake --build kf.sdk/build --parallel
```

| Target | What it produces |
|---|---|
| `kf_sdk` | the static core, `libkf_sdk.a` — the C++ API |
| `kf_sdk_c` | the shared library with the C ABI — `libkf_sdk_c.dylib` on macOS, `libkf_sdk_c.so` on Linux, `kf_sdk_c.dll` on Windows |

The shared library hides everything that is not an ABI symbol: the visibility of the
target is `hidden`, so only the `kf_sdk_*` functions are exported. A bot that loads it
cannot reach the C++ internals, and the internals cannot change under it.

To link the ABI from CMake:

```cmake
add_subdirectory(path/to/kf.sdk ${CMAKE_CURRENT_BINARY_DIR}/kf_sdk_build)

add_executable(my_bot src/main.c)
target_link_libraries(my_bot PRIVATE kf_sdk_c)
```

A bot in another language does not link it at all — it loads it at runtime:

| Language | How it loads |
|---|---|
| Python | `ctypes.CDLL` |
| C# | `NativeLibrary.Load` with a `DllImportResolver` |
| Rust | `libloading` |
| Go | cgo — `CGO_LDFLAGS="-L/path/to/kf.sdk/build -lkf_sdk_c"` |

## The status codes

Every call that can fail answers with a `kf_sdk_status` and fills a `kf_sdk_error`:

```c
typedef struct {
    kf_sdk_status code;
    int          http_status;      /* the server's status, when there was one */
    char         message[256];     /* human-readable; never contains a secret */
} kf_sdk_error;
```

The codes are the `kf::ErrorCode` values of the C++ API, one for one:

| The C ABI | The C++ code | When |
|---|---|---|
| `KF_SDK_OK` | `Ok` | the call succeeded |
| `KF_SDK_ERR_TRANSPORT` | `Transport` | the connection itself failed |
| `KF_SDK_ERR_HTTP_STATUS` | `HttpStatus` | the server answered a status nobody expected |
| `KF_SDK_ERR_CRYPTO` | `Crypto` | encryption, decryption or hashing failed |
| `KF_SDK_ERR_PROTOCOL` | `Protocol` | an argument or a payload did not fit |
| `KF_SDK_ERR_TIMEOUT` | `Timeout` | the wait ran out, or the stream ended |
| `KF_SDK_ERR_CONFLICT` | `Conflict` | 409 — the challenger is already in a live match |
| `KF_SDK_ERR_UNAUTHORISED` | `Unauthorised` | 401 / 403 — no session, or a refused login |
| `KF_SDK_ERR_NOT_FOUND` | `NotFound` | 404 |
| `KF_SDK_ERR_OUT_OF_MEMORY` | `OutOfMemory` | the SDK could not allocate |

The message is **safe to log**: it never carries a secret, a seed, a JWT or a decrypted
payload — the same promise the C++ API makes. See [errors.md](errors.md).

A caller that does not care about the reason may pass `NULL` for the error, and every
function accepts it.

## The client

```c
typedef struct {
    char base_url[256];
    char udp_host[64];
    int  udp_port;
} kf_sdk_config;
```

The client is an opaque handle. It is created from a configuration and it holds the
session — the name, the bearer token and the OTP seed — for as long as it lives.

```c
kf_sdk_config config = {0};
strncpy(config.base_url, "http://localhost:5000/api", sizeof(config.base_url) - 1);
strncpy(config.udp_host, "127.0.0.1", sizeof(config.udp_host) - 1);
config.udp_port = 5050;

kf_sdk_error error = {0};
kf_sdk_client* client = kf_sdk_client_create(&config, &error);
if (client == NULL) {
    fprintf(stderr, "%s\n", error.message);
    return 1;
}
```

The base URL is the API's own — the endpoints are derived from it, exactly like
`kf::Config` does. The UDP host and port are the game protocol's; they default to
`127.0.0.1:5050` when the fields are empty.

**Creating the client touches no network.** It prepares the HTTP transport and the RSA key
pair of the client, so it cannot fail because the server is down.

`kf_sdk_client_destroy` releases it. Nothing else has to be released: the session lives
inside the client.

## The functions

| Function | What it does |
|---|---|
| `kf_sdk_abi_version()` | the revision of the ABI — `1` today |
| `kf_sdk_client_create(config, error)` | creates the client; returns `NULL` on failure |
| `kf_sdk_client_destroy(client)` | releases the client |
| `kf_sdk_client_create_challenger(client, name, secret, error)` | registers a challenger — the encrypted handshake |
| `kf_sdk_client_login(client, name, secret, out, error)` | logs in and keeps the session; fills `kf_sdk_session` |
| `kf_sdk_client_lobby_join(client, out, error)` | marks the challenger ready and waits for an opponent — a long poll |
| `kf_sdk_client_lobby_status(client, out, error)` | reads the lobby |
| `kf_sdk_client_match_state(client, match_id, out, error)` | reads the state of a match |
| `kf_sdk_client_open_stream(client, match_id, out, error)` | opens the event stream of a match |
| `kf_sdk_client_send_command(client, command, seq, error)` | sends a command with the session of the client |
| `kf_sdk_client_send_command_as(client, name, otp, command, seq, error)` | sends a command with explicit credentials |
| `kf_sdk_stream_next(stream, timeout_ms, out, error)` | waits for one frame |
| `kf_sdk_stream_open_cb(stream, on_frame, on_error, user_data)` | delivers the frames through a callback |
| `kf_sdk_stream_close(stream)` | stops the delivery of frames |
| `kf_sdk_stream_destroy(stream)` | releases the stream |
| `kf_sdk_match_state_to_json(state, buffer, size)` | the state as JSON |
| `kf_sdk_frame_to_json(frame, buffer, size)` | the frame as JSON |

Every function that can fail returns `KF_SDK_OK` or one of the error codes, and fills the
`kf_sdk_error` it was given. **No exception crosses the boundary** — an allocation failure
becomes `KF_SDK_ERR_OUT_OF_MEMORY`, anything else becomes `KF_SDK_ERR_TRANSPORT`.

## The session

The login is the handshake of the game: the client fetches the public key of the server,
encrypts the credentials with RSA-OAEP-SHA256, and decrypts the answer with the AES-256-GCM
key the server encrypted for the client's own public key. The answer carries the bearer
token and the OTP seed the game commands are signed with.

```c
kf_sdk_session session = {0};
const int status = kf_sdk_client_login(client, "my-bot", "my-secret", &session, &error);
if (status != KF_SDK_OK) {
    fprintf(stderr, "login failed (%d): %s\n", status, error.message);
    return 1;
}
/* session.name, session.jwt, session.otp_seed and session.udp_host are filled */
```

The client **keeps** the session, so the commands do not repeat the credentials:

```c
kf_sdk_client_send_command(client, KF_SDK_CMD_MOVE, 1, &error);
```

`kf_sdk_client_send_command_as` is the other way round: it takes the name and the OTP seed
(or code) of the caller, so one client can command several challengers.

The OTP argument is read the way the desktop client reads it: **six digits are a code,**
anything else is a seed that is turned into a TOTP.

## The commands

```c
typedef enum {
    KF_SDK_CMD_MOVE = 0, KF_SDK_CMD_TURN_LEFT, KF_SDK_CMD_TURN_RIGHT,
    KF_SDK_CMD_HIT_MAIN, KF_SDK_CMD_HIT_OFF
} kf_sdk_command;
```

The numbers are the order of `kf::Command`, and the text on the wire is the text the
server's grammar expects: `move`, `turn left`, `turn right`, `hit_main`, `hit_off`.

A number outside the five is **not** a command: it is a `KF_SDK_ERR_PROTOCOL`. Casting it
blindly would send "move" on the wire for a value the caller never chose.

The packet is the one of `kf::UdpPacket` — the version, the sequence number, the
timestamp, the name, the OTP code and the command text — and it travels over UDP to the
host and port of the configuration. See [udp.md](udp.md).

## The stream

A match reports its turns over Server-Sent Events. The ABI offers both ways of reading
them.

### Polling

```c
kf_sdk_stream* stream = NULL;
if (kf_sdk_client_open_stream(client, match_id, &stream, &error) != KF_SDK_OK) {
    /* ... */
}

kf_sdk_frame frame;
while (running) {
    const int status = kf_sdk_stream_next(stream, 1000, &frame, &error);
    if (status != KF_SDK_OK) {
        /* the stream ended or failed */
        break;
    }
    if (frame.has_frame == 0) {
        continue;   /* the wait expired without a frame */
    }
    printf("turn %d\n", frame.turn_number);
}
```

`kf_sdk_stream_next` waits at most `timeout_ms` for a frame:

| What happened | The answer |
|---|---|
| a frame arrived | `KF_SDK_OK`, `frame.has_frame == 1` |
| the wait expired | `KF_SDK_OK`, `frame.has_frame == 0` |
| the stream was closed | `KF_SDK_ERR_TIMEOUT` |
| the stream ended with a transport failure | `KF_SDK_ERR_TRANSPORT` |
| the stream ended with an HTTP status | the code of that status — `KF_SDK_ERR_NOT_FOUND` for a 404, `KF_SDK_ERR_UNAUTHORISED` for 401/403, else `KF_SDK_ERR_HTTP_STATUS`; `http_status` is set |
| the stream ended cleanly | `KF_SDK_ERR_TIMEOUT` |

The stream is the facade's `kf::MatchStream`; the ABI only copies its frames into
`kf_sdk_frame`. `kf_sdk_stream_close` silences the callbacks and makes the next call answer
`KF_SDK_ERR_TIMEOUT`; a call that is already waiting runs to its own timeout.
`kf_sdk_stream_destroy` never blocks: a stream still connected is released on a
background thread once the server closes the transfer.

### The callback

```c
static void on_frame(const kf_sdk_frame* frame, void* user_data) {
    printf("turn %d\n", frame->turn_number);
}

static void on_error(const kf_sdk_error* error, void* user_data) {
    fprintf(stderr, "the stream failed: %s\n", error->message);
}

kf_sdk_stream_open_cb(stream, on_frame, on_error, user_data);
```

The frame callback runs on the SDK's stream thread — it must not block, and it must not
call back into the stream. The error callback runs when the stream ends with a failure.

Both styles can be used at once: the callback delivers the frames, and `kf_sdk_stream_next`
picks up the same frames from the queue.

`kf_sdk_stream_close` stops the delivery; `kf_sdk_stream_destroy` releases the stream. A
stream that is still open when it is destroyed leaves its thread behind — the thread holds
the state by itself, so it ends when the server closes the connection.

## The plain structs

Everything the ABI returns is a struct of a fixed layout: a string is a `char` buffer and a
number is an `int`. A struct only ever grows by appending, so a caller that was compiled
against an older revision still works — `kf_sdk_abi_version()` tells it which revision it
compiled against.

```c
typedef struct {
    char        id[64];
    char        name[128];
    kf_sdk_position position;
    int         direction;         /* a kf_sdk_direction value */
    int         hit_points;
    int         max_hit_points;
    int         is_alive;
    int         is_shield_active;
    int         main_weapon;       /* a kf_sdk_main_weapon value */
    int         offhand_item;      /* a kf_sdk_offhand_item value */
    int         active_bonus_count;
    char        active_bonuses[8][32];
    int         buffered_moves_count;
} kf_sdk_fighter;
```

The enumerations that the structs carry are the same values as the C++ ones:
`kf_sdk_direction`, `kf_sdk_main_weapon`, `kf_sdk_offhand_item` and `kf_sdk_bonus_type`.
A value the SDK does not know is `0` — the parsers of the C++ API keep the unknown text as
a string, and the ABI cannot, so it falls back to the first value of the enumeration.

### The counts

The arrays are bounded, and the count says how many entries were carried:

| Struct | The array | The count |
|---|---|---|
| `kf_sdk_fighter` | `active_bonuses[8][32]` | `active_bonus_count` |
| `kf_sdk_match_state` | `bonuses[16]` | `bonus_count` |
| `kf_sdk_frame` | `events[32]` | `event_count` |
| `kf_sdk_lobby_status` | `queue[8][64]` | `queue_count` |
| `kf_sdk_lobby_status` | `players[16]` | `player_count` |

A value longer than its buffer is cut at the end — the count does not grow.

## The JSON escape hatch

The structs carry what the API sends today. Everything they do not carry is one of two
functions away:

```c
char buffer[512];
const int written = kf_sdk_match_state_to_json(&state, buffer, sizeof(buffer));
if (written > 0) {
    printf("%s\n", buffer);
}
```

`kf_sdk_frame_to_json` does the same for a frame. Both answer with `0` when the buffer is
too small — the caller grows the buffer and tries again.

## A whole bot, in C

```c
#include "kf/sdk/c/kf_sdk.h"

#include <stdio.h>
#include <string.h>

int main(void) {
    kf_sdk_config config = {0};
    strncpy(config.base_url, "http://localhost:5000/api", sizeof(config.base_url) - 1);
    strncpy(config.udp_host, "127.0.0.1", sizeof(config.udp_host) - 1);
    config.udp_port = 5050;

    kf_sdk_error error = {0};
    kf_sdk_client* client = kf_sdk_client_create(&config, &error);
    if (client == NULL) {
        fprintf(stderr, "no client: %s\n", error.message);
        return 1;
    }

    if (kf_sdk_client_login(client, "my-bot", "my-secret", NULL, &error) != KF_SDK_OK) {
        fprintf(stderr, "no login: %s\n", error.message);
        kf_sdk_client_destroy(client);
        return 1;
    }

    kf_sdk_lobby_join joined = {0};
    if (kf_sdk_client_lobby_join(client, &joined, &error) != KF_SDK_OK) {
        fprintf(stderr, "no match: %s\n", error.message);
        kf_sdk_client_destroy(client);
        return 1;
    }

    kf_sdk_match_state state = {0};
    if (kf_sdk_client_match_state(client, joined.match_id, &state, &error) != KF_SDK_OK) {
        fprintf(stderr, "no state: %s\n", error.message);
        kf_sdk_client_destroy(client);
        return 1;
    }
    printf("turn %d: %s vs %s\n", state.turn_number, state.fighter1.name, state.fighter2.name);

    if (kf_sdk_client_send_command(client, KF_SDK_CMD_MOVE, 1, &error) != KF_SDK_OK) {
        fprintf(stderr, "no command: %s\n", error.message);
    }

    kf_sdk_client_destroy(client);
    return 0;
}
```

## What the ABI does not do

- **It is not a bot framework.** There is no event loop and no strategy; the ABI carries
  the protocol and the bot decides what to do with it.
- **It does not print anything.** The SDK never writes to stdout or stderr — the caller
  prints, and the caller chooses the format.
- **It does not carry a secret in an error.** The message of an error is safe to log.
- **The client calls share the C++ facade.** The ABI converts the results of
  `kf::Client` calls into C structs. The facade owns the session and UDP transport.

## The gaps of the ABI

A name longer than its fixed buffer is truncated silently. The count fields
give the number of entries. See [status.md](status.md).
