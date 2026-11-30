# The UDP packet

The game commands travel over UDP, not over HTTP. Each one is a small JSON object.

```cpp
#include "kf/sdk/UdpPacket.hpp"
```

## The packet

```cpp
struct UdpPacket {
    uint8_t protocolVersion = 1;  // "v"
    uint32_t sequenceNumber = 0;  // "seq"
    int64_t timestamp = 0;        // "ts" (unix milliseconds)
    std::string challengerName;   // "n"
    std::string otpCode;          // "otp"
    std::string commandText;      // "cmd"

    [[nodiscard]] std::string toJson() const;

    [[nodiscard]] static auto fromJson(const std::string& jsonStr) -> Result<UdpPacket>;
};
```

The six field names are the server's own — `kf.api/Infrastructure/Models/UdpPacket.cs`
declares them with exactly these `JsonPropertyName` attributes. The SDK does not rename
them.

| Field | Type | What it is |
|---|---|---|
| `v` | `uint8_t` | the protocol version — **always 1**; the server rejects anything else |
| `seq` | `uint32_t` | the sequence number, so a receiver can spot a lost packet |
| `ts` | `int64_t` | the Unix timestamp in **milliseconds**, for latency compensation |
| `n` | `string` | the challenger's name — the fighter's id in the engine |
| `otp` | `string` | the TOTP code that authenticates the command |
| `cmd` | `string` | the command text |

## Writing a packet

```cpp
kf::UdpPacket packet;
packet.protocolVersion = 1;
packet.sequenceNumber = nextSequence();
packet.timestamp = std::chrono::duration_cast<std::chrono::milliseconds>(
                       std::chrono::system_clock::now().time_since_epoch()).count();
packet.challengerName = session.name;
packet.otpCode = *kf::crypto::OtpService::generateTotp(session.otpSeed);
packet.commandText = kf::toString(kf::Command::Move);   // "move"

const std::string body = packet.toJson();
```

`toString(kf::Command::Move)` gives `"move"` — the exact spelling the server's grammar
accepts. See [protocol.md](protocol.md).

**The OTP is per packet.** The server authenticates every command with the challenger's
TOTP, so a code that was used once cannot be replayed. Generate a fresh code for every
packet.

## Reading a packet

```cpp
const auto packet = kf::UdpPacket::fromJson(body);
if (!packet) {
    // ErrorCode::Protocol - the body is not JSON, or it does not carry the fields
    std::cerr << packet.error().message << "\n";
    return;
}

if (packet->commandText == "move") {
    // ...
}
```

`fromJson` **never throws**:

- a body that is not JSON at all → `ErrorCode::Protocol`, "Invalid JSON for UdpPacket";
- a body that is JSON but does not carry the packet's fields → `ErrorCode::Protocol`,
  "The UDP packet does not match its shape: …".

## What the server checks

The server validates the packet before it acts on it
(`kf.api/Infrastructure/Models/UdpPacket.cs`, `Validate()`):

- `v` must be **1**;
- `n` must not be empty;
- `otp` must not be empty;
- `cmd` must not be empty;
- the command must parse — `^move$`, `^hit_(main|off)$` or `^turn\s+(left|right)$` in
  `CommandParser.cs` — and must be valid on its own.

Then the OTP is checked against the challenger's seed, and the command is rate-limited per
challenger.

## The command text

`cmd` is the **text** of the command, not a number:

| `kf::Command` | `cmd` |
|---|---|
| `Move` | `"move"` |
| `TurnLeft` | `"turn left"` |
| `TurnRight` | `"turn right"` |
| `HitMain` | `"hit_main"` |
| `HitOff` | `"hit_off"` |

`kf::parseCommand` reads it back, leniently about whitespace but strict about the
underscore: `"hit main"` and `"hitmain"` are **not** commands.

## The transport is not built yet

`kf::UdpPacket` is the **payload**. The socket that sends it — the UDP client, the
authentication, the rate limit — is not part of the SDK yet. See
[status.md](status.md).

The one place that sends the packet today is the **C ABI**: `kf_sdk_client_send_command`
builds it, signs it with a TOTP and puts it on the wire, because a bot in another
language has no other way to play. See [c-abi.md](c-abi.md).
