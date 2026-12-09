# Пакет UDP

Игровые команды передаются по UDP. Каждая команда представляет собой небольшой объект JSON.

```cpp
#include "kf/sdk/UdpPacket.hpp"
```

## Формат пакета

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

Имена всех шести полей совпадают с именами в атрибутах `JsonPropertyName` в
`kf.api/Infrastructure/Models/UdpPacket.cs`. SDK использует их без изменений.

| Поле | Тип | Назначение |
|---|---|---|
| `v` | `uint8_t` | Версия протокола. Сервер принимает только значение **1** |
| `seq` | `uint32_t` | Порядковый номер, по которому получатель может обнаружить потерю пакета |
| `ts` | `int64_t` | Метка времени Unix в **миллисекундах** для компенсации задержки |
| `n` | `string` | Имя участника, которое служит идентификатором бойца в игровом движке |
| `otp` | `string` | Код TOTP для аутентификации команды |
| `cmd` | `string` | Текст команды |

## Запись пакета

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

Вызов `toString(kf::Command::Move)` возвращает `"move"` в точном соответствии
с синтаксисом сервера. См. [описание протокола](protocol.ru.md).

**Каждый пакет проходит проверку OTP.** Сервер аутентифицирует каждую команду с помощью
TOTP участника, поэтому уже использованный код нельзя воспроизвести. Генерируйте код
для каждого пакета.

## Чтение пакета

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

`fromJson` **не выбрасывает исключений**.

- Если тело нельзя разобрать как JSON, функция возвращает `ErrorCode::Protocol` с сообщением
  `"Invalid JSON for UdpPacket"`.
- Если JSON разобран, но его поля не соответствуют формату пакета, функция возвращает
  `ErrorCode::Protocol` с сообщением `"The UDP packet does not match its shape: …"`.

## Проверки на сервере

Перед выполнением команды сервер проверяет пакет методом `Validate()` из
`kf.api/Infrastructure/Models/UdpPacket.cs`.

- В поле `v` должно быть значение **1**.
- Поля `n`, `otp` и `cmd` должны быть заполнены.
- Команда должна соответствовать одному из шаблонов `^move$`, `^hit_(main|off)$`
  или `^turn\s+(left|right)$` из `CommandParser.cs` и пройти проверку допустимости.

Затем сервер проверяет OTP по секретному ключу участника и применяет ограничение частоты
команд для этого участника.

## Текст команды

Поле `cmd` содержит строковое представление команды.

| `kf::Command` | `cmd` |
|---|---|
| `Move` | `"move"` |
| `TurnLeft` | `"turn left"` |
| `TurnRight` | `"turn right"` |
| `HitMain` | `"hit_main"` |
| `HitOff` | `"hit_off"` |

Функция `kf::parseCommand` допускает лишние пробелы, но учитывает знак подчёркивания.
Строки `"hit main"` и `"hitmain"` не распознаются как команды.

## Транспорт

`kf::UdpPacket` хранит полезную нагрузку. С сокетом работают `kf::udp::IUdpClient`
и `UdpClient`. Класс `kf::CommandClient` формирует пакет, подписывает его с помощью TOTP
и отправляет через этот транспорт. Для отправки через фасад используется `kf::Client::sendCommand`.

Вызовы C ABI отправляют команды через тот же фасад и используют общий транспорт UDP.
