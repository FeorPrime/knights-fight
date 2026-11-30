# The HTTP transport and the event stream

```cpp
#include "kf/sdk/http/IHttpClient.hpp"
#include "kf/sdk/http/CprHttpClient.hpp"
#include "kf/sdk/http/SseFrameParser.hpp"
#include "kf/sdk/http/SseOutcome.hpp"
#include "kf/sdk/http/IEventStream.hpp"
#include "kf/sdk/http/CprEventStream.hpp"
```

The namespace is `kf::http`.

## The transport

```cpp
struct HttpResponse {
    int status;
    std::string body;
};

struct MultipartFile {
    std::string fieldName;
    std::string fileName;
    std::string contentType;
    std::vector<std::byte> data;
};

class IHttpClient {
public:
    virtual ~IHttpClient() = default;

    [[nodiscard]] virtual auto get(std::string_view url, std::string_view bearerToken = {})
        -> Result<HttpResponse> = 0;

    [[nodiscard]] virtual auto post(std::string_view url, std::string body,
                                    std::string_view contentType,
                                    std::string_view bearerToken = {})
        -> Result<HttpResponse> = 0;

    [[nodiscard]] virtual auto postMultipart(std::string_view url, const MultipartFile& file,
                                            std::string_view bearerToken)
        -> Result<HttpResponse> = 0;
};
```

`CprHttpClient` is the implementation. **cpr stays in the implementation files** — no public
header of the SDK includes `cpr/cpr.h`, so a consumer of the SDK needs no cpr headers.

### The bearer token

The protected endpoints — the lobby's long poll, the avatar upload — need the JWT. It
travels as `Authorization: Bearer <token>`.

**An empty token travels in no header at all.** The anonymous endpoints must not see an
empty `Authorization: Bearer`, so the default argument is `{}` and the header is only added
when the token is not empty.

```cpp
const auto response = http.get(config.lobbyStatusUrl, {});           // anonymous
const auto response = http.get(config.lobbyStatusUrl, session.jwt);  // with the token
```

### The default argument lives on the interface only

`IHttpClient::get` declares the token as `std::string_view bearerToken = {}`. The
**override in `CprHttpClient` does not repeat it** — and a default argument is not
inherited by an override. So a call through the concrete type needs the argument spelled
out, while a call through the interface may leave it out:

```cpp
kf::http::CprHttpClient cpr;

cpr.get(url);            // does NOT compile - no default on the override
cpr.get(url, {});        // compiles - the empty token
cpr.post(url, body, "application/json");          // does NOT compile
cpr.post(url, body, "application/json", {});      // compiles

const kf::http::IHttpClient& http = cpr;
http.get(url);           // compiles - the default comes from the interface
```

This is a wart of the code, not a choice; it is listed in [status.md](status.md).

### A non-2xx is not an error

**The transport reports transport failures, not HTTP failures.** A 404 or a 503 comes back
as a *successful* call with `status` set to that code:

```cpp
const auto response = http.get(url, {});
if (!response) {
    // the connection failed - ErrorCode::Transport
    return;
}

if (response->status < 200 || response->status >= 300) {
    // the server answered with a status - map it yourself
    return std::unexpected(makeError(errorCodeForStatus(response->status),
                                     "the server answered " + std::to_string(response->status),
                                     response->status));
}
```

`errorCodeForStatus` maps the status onto the code; see [errors.md](errors.md) for the
table and for the 2xx gotcha.

### The error kinds

| Failure | Code |
|---|---|
| cpr reported a transport error (refused, reset, DNS) | `Transport` — the message names the method and the URL |
| `std::bad_alloc` | `OutOfMemory` |
| anything else | `Transport` — a generic message |

### Posting

`post` takes the body and its content type:

```cpp
const auto response = http.post(config.loginUrl, envelope, "application/json", {});
```

`postMultipart` posts one file part as `multipart/form-data` — this is what the avatar
upload uses:

```cpp
const kf::http::MultipartFile file{
    .fieldName = "file",
    .fileName = "avatar.png",
    .contentType = "image/png",
    .data = bytes,
};
const auto response = http.postMultipart(config.challengerUrl + "/" + id + "/avatar", file, session.jwt);
```

### Substituting it in a test

`IHttpClient` is the seam. A test writes its own implementation and never touches the
network:

```cpp
class FakeHttpClient final : public kf::http::IHttpClient {
public:
    auto get(std::string_view, std::string_view = {}) -> kf::Result<kf::http::HttpResponse> override {
        return kf::http::HttpResponse{200, body};
    }
    // ...
};
```

## The SSE frame parser

The Server-Sent Events stream arrives in chunks that cut wherever the network likes, so
the parser keeps the unfinished tail of the last chunk until the rest of the frame arrives.

```cpp
class SseFrameParser {
public:
    std::vector<std::string> feed(std::string_view chunk);
};
```

It is a **pure function of the bytes it is fed** — the only state is the incomplete tail.

```cpp
kf::http::SseFrameParser parser;
for (const auto& chunk : chunks) {
    for (const auto& frame : parser.feed(chunk)) {
        handle(frame);   // the payload of one frame
    }
}
```

What it does:

- A frame ends at a **blank line** (`\n\n`).
- The payload is the **`data:` lines** of the block, joined with newlines. A single space
  after the colon is dropped.
- Lines that are not `data:` — the `event:`, the `id:`, a comment — are ignored.
- A frame with an **empty payload is not returned** at all.

The parser hands back the **payload**, not the raw block: the JSON of the frame.

## The event stream

```cpp
class IEventStream {
public:
    virtual ~IEventStream() = default;

    using FrameHandler = std::function<void(std::string_view frame)>;

    [[nodiscard]] virtual auto run(const FrameHandler& handler) -> SseOutcome = 0;
};

class CprEventStream final : public IEventStream {
public:
    explicit CprEventStream(std::string url);
    [[nodiscard]] auto run(const FrameHandler& handler) -> SseOutcome override;
};
```

`run` reads the stream **until it ends**, calling the handler for every frame. It blocks
for as long as the server keeps the connection open, so it belongs on a thread of its own.

```cpp
kf::http::CprEventStream stream(config.matchStreamUrlFor(matchId));

const auto outcome = stream.run([](std::string_view frame) {
    const auto parsed = kf::parseMatchEventFrameText(frame);
    if (parsed) {
        handle(*parsed);
    }
});

const auto message = kf::http::describeStreamOutcome(outcome);
if (!message.empty()) {
    std::cerr << message << "\n";
}
```

The handler runs **on the thread that called `run()`**. An exception thrown by the handler
does not escape into the C frames of libcurl — it is swallowed, because unwinding through
them would be undefined behaviour.

### The outcome

```cpp
using SseOutcome = std::expected<int, std::string>;
```

The value is the **HTTP status the server answered**:

| | |
|---|---|
| `200` | the stream ran and ended |
| `404` | there is no match with that id |
| any other | the server answered with that status |
| an error | the transport failed — a refused connection, a stream reset half way |

**A transport error replaces the status on purpose.** libcurl keeps the last status it
saw, so a stream that died half way still says `200`; only the error tells the truth.

```cpp
const auto outcome = stream.run(handler);
if (!outcome) {
    // the connection died
} else if (*outcome == 404) {
    // no such match
}
```

### Describing the outcome

```cpp
[[nodiscard]] auto describeStreamOutcome(const SseOutcome& outcome) -> std::string;
```

Turns the outcome into the message that reports it. **An empty message means the stream
ended well and there is nothing to say.**

| Outcome | Message |
|---|---|
| transport error | `"The stream ended: <the error>."` |
| 404 | `"There is no match with that id."` |
| any other status | `"The stream ended (HTTP <status>)."` |
| 200 | `""` — empty |

## The whole exchange, end to end

The SDK supplies the pieces; `kf::MatchClient` and `kf::MatchStream` tie them
together (`kf::Client::matchState` and `openStream` are the facade calls). The
manual exchange below is what they do under the hood. See [client.md](client.md).

```cpp
const kf::Config config;
kf::http::CprHttpClient http;

const auto response = http.get(config.matchStateUrlFor(matchId), {});
if (!response) { /* transport */ }

const auto state = kf::parseMatchStateText(response->body);
if (!state) { /* protocol */ }
```

A bot in another language reaches the same transport through the **C ABI**:
`kf_sdk_client_match_state` and `kf_sdk_client_open_stream`. See
[c-abi.md](c-abi.md).
