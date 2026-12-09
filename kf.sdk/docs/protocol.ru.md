# Протокол, перечисления и модели

Поведение, которое описывают эти модели, определено в [правилах игры](../../docs/rules.md).

Формат обмена описан в двух заголовках. В `kf/sdk/Enums.hpp` перечислены допустимые имена,
а в `kf/sdk/Models.hpp` определена структура полезной нагрузки.

## Перечисления

```cpp
#include "kf/sdk/Enums.hpp"

enum class Direction { North, East, South, West };
enum class MainWeapon { Sword, Spear, Bow };
enum class OffhandItem { Shield, Hammer, GrapplingHook };
enum class BonusType { Heart, Horse, Reverse, Ring, Tp, Bolt, Storm };
enum class Command { Move, TurnLeft, TurnRight, HitMain, HitOff };
```

Имена перечислений составляют **контракт с сервером**. Их определение хранится в одном
месте, поэтому отдельные копии не могут разойтись.

### Имена в протоколе

`toString` возвращает строку, которая передаётся по сети.

| Значение перечисления | `toString` |
|---|---|
| `Direction::North` | `"North"` |
| `MainWeapon::Sword` | `"Sword"` |
| `OffhandItem::GrapplingHook` | `"GrapplingHook"` |
| `BonusType::Tp` | `"Tp"` |
| `Command::Move` | `"move"` |
| `Command::TurnLeft` | `"turn left"` |
| `Command::TurnRight` | `"turn right"` |
| `Command::HitMain` | `"hit_main"` |
| `Command::HitOff` | `"hit_off"` |

Команды пишутся в нижнем регистре в соответствии с шаблонами сервера `^move$`,
`^hit_(main|off)$` и `^turn\s+(left|right)$` из
`kf.api/Infrastructure/Models/Commands/CommandParser.cs`.

Для неизвестного значения перечисления `toString` возвращает **пустую строку**.
Это защищает от непреднамеренной отправки `"move"`, если извне поступило значение,
для которого нет команды, например произвольное число из C ABI.

### Разбор строк

```cpp
[[nodiscard]] auto parseDirection(std::string_view text) noexcept -> std::optional<Direction>;
[[nodiscard]] auto parseMainWeapon(std::string_view text) noexcept -> std::optional<MainWeapon>;
[[nodiscard]] auto parseOffhandItem(std::string_view text) noexcept -> std::optional<OffhandItem>;
[[nodiscard]] auto parseBonusType(std::string_view text) noexcept -> std::optional<BonusType>;
[[nodiscard]] auto parseCommand(std::string_view text) noexcept -> std::optional<Command>;
```

Функции разбора не выбрасывают исключений и не выделяют память. Для неизвестного
значения возвращается **пустой `std::optional`**, поэтому новое значение не прерывает
работу бота.

```cpp
if (const auto weapon = kf::parseMainWeapon(fighter.mainWeapon)) {
    switch (*weapon) {
        case kf::MainWeapon::Sword: /* ... */ break;
        // ...
    }
}
// an unknown weapon leaves the optional empty - and the string is still there
```

Регистр не учитывается. Обработка пробелов зависит от вида разбираемого значения.

| Функция | `"North"` | `"North "` | `" move "` | `"turn  left"` | `"hit main"` |
|---|---|---|---|---|---|
| Разбор значений перечислений | ✅ | ❌ | ❌ | ❌ | ❌ |
| `parseCommand` | ❌ | ❌ | ✅ | ✅ | ❌ |

Имена значений сверяются с перечислениями сервера посимвольно без учёта регистра.
При разборе команд несколько пробелов подряд обрабатываются как один, чтобы лишний
пробел в тексте UDP-пакета не сорвал ход. Подчёркивание в `hit_main` входит в имя команды.
Строки `"hit main"` и `"hitmain"` отклоняются.

### Строки в моделях

В моделях хранятся строки сервера. Перечисления позволяют получить из них типизированные
значения. Когда на сервере появляется новое оружие, его имя остаётся в модели, а
`parseMainWeapon` возвращает пустой `std::optional`.

## Модели

```cpp
#include "kf/sdk/Models.hpp"

struct Position { int x; int y; };

struct FighterState {
    std::string id;
    std::string name;
    Position position;
    std::string direction;
    int hitPoints;
    int maxHitPoints;
    bool isAlive;
    bool isShieldActive;
    std::string mainWeapon;
    std::string offhandItem;
    std::vector<std::string> activeBonuses;
    int bufferedMovesCount;
};

struct BonusState {
    std::string id;
    std::string type;
    Position position;
    int hitPoints;
    bool isCollected;
    bool isDestroyed;
};

struct MatchState {
    std::string matchId;
    std::string status;
    std::string winner;
    int turnNumber;
    Position boundsMin;
    Position boundsMax;
    FighterState fighter1;
    FighterState fighter2;
    std::vector<BonusState> bonuses;
};

struct MatchEvent {
    std::string eventType;
    std::string description;
    std::string subjectId;
    bool hasPosition;
    Position position;
    bool hasValue;
    int value;
};

struct MatchEventFrame {
    std::string matchId;
    std::string kind;         // "state" or "turn"
    int turnNumber;
    std::vector<MatchEvent> events;
    MatchState state;
};
```

Имена полей совпадают с именами camelCase в ответах API, поэтому преобразовывать их
при чтении не нужно.

В `MatchEvent` есть необязательные поля. API передаёт `null` для отсутствующих данных.
В таком случае `subjectId` остаётся пустым, а `hasPosition` и `hasValue` показывают,
присутствуют ли позиция и значение.

### Лобби и сессия

```cpp
struct LobbyJoin {
    bool success;
    std::string message;     // the server's own message
    std::string matchId;     // empty when no match started
    std::string opponent;    // empty when no match started
};

struct LobbyPlayer {
    std::string name;
    bool isReady;
    std::string status;
    std::string lastActive;   // ISO-8601
    std::string readySince;   // ISO-8601, empty when never
    std::string avatarUrl;
    std::string matchId;      // empty when the player is not fighting
    std::string opponent;     // empty when the player is not fighting
};

struct LobbyStatus {
    int waitingCount;
    std::vector<std::string> queue;
    std::vector<LobbyPlayer> players;
};

struct AuthSession {
    std::string name;
    std::string jwt;
    std::string otpSeed;
    std::string udpHost;
};
```

Это структуры данных. `kf::LobbyClient` читает ответы лобби и возвращает `LobbyJoin`
и `LobbyStatus`. См. [раздел о состоянии SDK](status.ru.md).

## Чтение полезной нагрузки

Можно разобрать полезную нагрузку с явной проверкой или воспользоваться `get<T>()`.

### Разбор с проверкой через `parseMatchState` и связанные функции

```cpp
[[nodiscard]] auto parseMatchState(const nlohmann::json& json) -> Result<MatchState>;
[[nodiscard]] auto parseMatchEventFrame(const nlohmann::json& json) -> Result<MatchEventFrame>;
[[nodiscard]] auto parseMatchStateText(std::string_view text) -> Result<MatchState>;
[[nodiscard]] auto parseMatchEventFrameText(std::string_view text) -> Result<MatchEventFrame>;
```

Эти функции проверяют структуру данных и возвращают ошибку протокола при несоответствии.
Исключения не выбрасываются.

```cpp
const auto state = kf::parseMatchStateText(response->body);
if (!state) {
    // the message names the field that did not fit
    std::cerr << state.error().message << "\n";
    return;
}
std::cout << state->fighter1.name << "\n";
```

Варианты с суффиксом `Text` принимают тело в том виде, в каком оно пришло по сети.
Синтаксическая ошибка JSON, как и несоответствие структуры, возвращается как ошибка
протокола.

### Разбор через `get<T>()` из nlohmann

```cpp
const auto json = nlohmann::json::parse(body);
const auto frame = json.get<kf::MatchEventFrame>();
```

При несоответствии данных целевая модель сохраняет значения по умолчанию. Преобразование
не выбрасывает исключений и не содержит отдельного канала ошибок, поэтому модель с
ошибочными данными невозможно отличить от пустой модели. Используйте этот вариант
для заведомо корректной нагрузки, а для остальных случаев выбирайте разбор с проверкой.

Оба способа используют одни и те же функции разбора структур в `kf.sdk/src/Models.cpp`.
Список обязательных полей у них общий.

### Обязательные поля

Разбор с проверкой завершается ошибкой, если обязательное поле отсутствует или имеет
неверный тип.

| Структура | Поля и типы |
|---|---|
| `Position` | `x`, `y` — целые числа |
| `FighterState` | `id`, `name`, `direction`, `mainWeapon`, `offhandItem` — строки. `position` — объект. `hitPoints`, `maxHitPoints`, `bufferedMovesCount` — целые числа. `isAlive`, `isShieldActive` — логические значения. `activeBonuses` — массив строк |
| `BonusState` | `id`, `type` — строки. `position` — объект. `hitPoints` — целое число. `isCollected`, `isDestroyed` — логические значения |
| `MatchState` | `matchId`, `status`, `winner` — строки. `turnNumber` — целое число. `boundsMin`, `boundsMax`, `fighter1`, `fighter2` — объекты. `bonuses` — массив |
| `MatchEvent` | `eventType`, `description` — строки. Необязательные поля `subjectId`, `position`, `value` содержат соответственно строку, объект и целое число либо `null` |
| `MatchEventFrame` | `matchId`, `kind` — строки. `turnNumber` — целое число. `events` — массив. `state` — объект |

В `winner` записывается имя из перечисления сервера. До определения победителя
это `"None"`, значение `null` не используется. В первом кадре потока в поле `kind`
указано `"state"`, массив `events` пуст, а `state` содержит полное состояние.
В кадре завершённого хода в поле `kind` указано `"turn"`.

Боты на других языках читают те же модели через **C ABI** в виде структур
`kf_sdk_match_state` и `kf_sdk_frame`. См. [документацию C ABI](c-abi.ru.md).
