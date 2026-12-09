# C ABI

C ABI позволяет ботам на Python, C#, Rust и Go работать с SDK. Бот загружает одну разделяемую библиотеку и вызывает функции C. На границе ABI используются буферы и структуры фиксированного размера. Типы C++ и исключения за неё не выходят.

```c
#include "kf/sdk/c/kf_sdk.h"
```

Оба заголовка находятся в `kf.sdk/include/kf/sdk/c/`.

| Заголовок | Содержимое |
|---|---|
| `kf_sdk_types.h` | Коды статуса, ошибка, конфигурация, сессия и структуры данных |
| `kf_sdk.h` | Функции |

## Сборка

У C ABI отдельная цель CMake рядом со статическим ядром.

```shell
cmake -S kf.sdk -B kf.sdk/build -DCMAKE_BUILD_TYPE=Release
cmake --build kf.sdk/build --parallel
```

| Цель | Результат |
|---|---|
| `kf_sdk` | Статическое ядро `libkf_sdk.a` с API C++ |
| `kf_sdk_c` | Разделяемая библиотека с C ABI: `libkf_sdk_c.dylib` на macOS, `libkf_sdk_c.so` на Linux, `kf_sdk_c.dll` на Windows |

Цель собрана с видимостью `hidden`. Библиотека экспортирует только функции `kf_sdk_*`, поэтому внутренние символы C++ не входят в ABI.

Подключение ABI из CMake

```cmake
add_subdirectory(path/to/kf.sdk ${CMAKE_CURRENT_BINARY_DIR}/kf_sdk_build)

add_executable(my_bot src/main.c)
target_link_libraries(my_bot PRIVATE kf_sdk_c)
```

Способы подключения из других языков указаны в таблице. Python, C# и Rust загружают библиотеку во время выполнения. Go компонует программу с ней при сборке.

| Язык | Как подключить библиотеку |
|---|---|
| Python | `ctypes.CDLL` |
| C# | `NativeLibrary.Load` с `DllImportResolver` |
| Rust | `libloading` |
| Go | cgo с `CGO_LDFLAGS="-L/path/to/kf.sdk/build -lkf_sdk_c"` |

## Коды статуса

Функция, которая может завершиться ошибкой, возвращает `kf_sdk_status` и заполняет `kf_sdk_error`.

```c
typedef struct {
    kf_sdk_status code;
    int          http_status;      /* the server's status, when there was one */
    char         message[256];     /* human-readable; never contains a secret */
} kf_sdk_error;
```

Каждому коду ABI соответствует значение `kf::ErrorCode` из API C++.

| Код C ABI | Код C++ | Условие |
|---|---|---|
| `KF_SDK_OK` | `Ok` | Успешный вызов |
| `KF_SDK_ERR_TRANSPORT` | `Transport` | Сбой соединения |
| `KF_SDK_ERR_HTTP_STATUS` | `HttpStatus` | Сервер вернул неожиданный статус |
| `KF_SDK_ERR_CRYPTO` | `Crypto` | Сбой шифрования, расшифрования или хеширования |
| `KF_SDK_ERR_PROTOCOL` | `Protocol` | Некорректный аргумент или данные |
| `KF_SDK_ERR_TIMEOUT` | `Timeout` | Истекло время ожидания или поток завершился |
| `KF_SDK_ERR_CONFLICT` | `Conflict` | 409 — участник уже играет в активном матче |
| `KF_SDK_ERR_UNAUTHORISED` | `Unauthorised` | 401 или 403 — сессии нет либо во входе отказано |
| `KF_SDK_ERR_NOT_FOUND` | `NotFound` | 404 |
| `KF_SDK_ERR_OUT_OF_MEMORY` | `OutOfMemory` | SDK не смог выделить память |

Сообщение **можно записывать в журнал**. Как и в API C++, оно не содержит секрет, исходный ключ OTP, JWT или расшифрованные данные. См. [обработку ошибок](errors.ru.md).

Если подробности ошибки не нужны, передайте `NULL` в параметре ошибки. Это допустимо для каждой функции с таким параметром.

## Клиент

```c
typedef struct {
    char base_url[256];
    char udp_host[64];
    int  udp_port;
} kf_sdk_config;
```

Клиент представлен непрозрачным дескриптором. Он создаётся из конфигурации и хранит имя участника, bearer-токен и исходный ключ OTP до освобождения.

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

Укажите базовый URL API. Пути конечных точек строятся из него по тем же правилам, что в `kf::Config`. Хост и порт UDP относятся к игровому протоколу. При пустых полях используются `127.0.0.1` и порт `5050`.

При создании клиента SDK подготавливает HTTP-транспорт и пару ключей RSA локально. Доступность сервера на этот вызов не влияет.

`kf_sdk_client_destroy` освобождает клиент вместе с его сессией.

## Функции

| Функция | Назначение |
|---|---|
| `kf_sdk_abi_version()` | Номер редакции ABI. Текущее значение — `1` |
| `kf_sdk_client_create(config, error)` | Создаёт клиент. При сбое возвращает `NULL` |
| `kf_sdk_client_destroy(client)` | Освобождает клиент |
| `kf_sdk_client_create_challenger(client, name, secret, error)` | Регистрирует участника через зашифрованный обмен |
| `kf_sdk_client_login(client, name, secret, out, error)` | Выполняет вход, сохраняет сессию и заполняет `kf_sdk_session` |
| `kf_sdk_client_lobby_join(client, out, error)` | Помечает участника готовым и ждёт соперника, удерживая запрос открытым |
| `kf_sdk_client_lobby_status(client, out, error)` | Читает статус лобби |
| `kf_sdk_client_match_state(client, match_id, out, error)` | Читает состояние матча |
| `kf_sdk_client_open_stream(client, match_id, out, error)` | Открывает поток событий матча |
| `kf_sdk_client_send_command(client, command, seq, error)` | Отправляет команду с учётными данными текущей сессии |
| `kf_sdk_client_send_command_as(client, name, otp, command, seq, error)` | Отправляет команду с явно указанными учётными данными |
| `kf_sdk_stream_next(stream, timeout_ms, out, error)` | Ожидает один кадр |
| `kf_sdk_stream_open_cb(stream, on_frame, on_error, user_data)` | Доставляет кадры через функцию обратного вызова |
| `kf_sdk_stream_close(stream)` | Останавливает доставку кадров |
| `kf_sdk_stream_destroy(stream)` | Освобождает поток |
| `kf_sdk_match_state_to_json(state, buffer, size)` | Преобразует состояние в JSON |
| `kf_sdk_frame_to_json(frame, buffer, size)` | Преобразует кадр в JSON |

Функция, которая может завершиться сбоем, возвращает `KF_SDK_OK` или код ошибки и заполняет переданную `kf_sdk_error`. ABI перехватывает исключения. Сбой выделения памяти преобразуется в `KF_SDK_ERR_OUT_OF_MEMORY`, остальные исключения — в `KF_SDK_ERR_TRANSPORT`.

## Сессия

При входе клиент запрашивает публичный ключ сервера и шифрует учётные данные через RSA-OAEP-SHA256. Ответ расшифровывается с помощью ключа AES-256-GCM, который сервер зашифровал публичным ключом клиента. Ответ содержит bearer-токен и исходный ключ OTP для подписи игровых команд.

```c
kf_sdk_session session = {0};
const int status = kf_sdk_client_login(client, "my-bot", "my-secret", &session, &error);
if (status != KF_SDK_OK) {
    fprintf(stderr, "login failed (%d): %s\n", status, error.message);
    return 1;
}
/* session.name, session.jwt, session.otp_seed and session.udp_host are filled */
```

Клиент сохраняет сессию, поэтому учётные данные достаточно передать при входе.

```c
kf_sdk_client_send_command(client, KF_SDK_CMD_MOVE, 1, &error);
```

`kf_sdk_client_send_command_as` принимает имя и исходный ключ OTP или готовый код. Этот вызов позволяет одному клиенту управлять несколькими участниками.

Аргумент OTP трактуется так же, как в настольном клиенте. Строка из шести цифр считается готовым кодом. Из любого другого значения как из исходного ключа вычисляется TOTP.

## Команды

```c
typedef enum {
    KF_SDK_CMD_MOVE = 0, KF_SDK_CMD_TURN_LEFT, KF_SDK_CMD_TURN_RIGHT,
    KF_SDK_CMD_HIT_MAIN, KF_SDK_CMD_HIT_OFF
} kf_sdk_command;
```

Числа соответствуют порядку значений в `kf::Command`. При передаче по сети команды записываются в формате, ожидаемом сервером: `move`, `turn left`, `turn right`, `hit_main`, `hit_off`.

Число вне этого диапазона вызывает `KF_SDK_ERR_PROTOCOL`. Простое приведение типа могло бы отправить `move` вместо недопустимого значения.

Пакет `kf::UdpPacket` содержит версию, порядковый номер, метку времени, имя, код OTP и текст команды. Он отправляется по UDP на хост и порт из конфигурации. См. [UDP-протокол](udp.ru.md).

## Поток событий

Сервер сообщает о ходе матча через Server-Sent Events (SSE). ABI поддерживает чтение кадров по запросу и через обратный вызов.

### Чтение по запросу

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

`kf_sdk_stream_next` ждёт кадр не дольше `timeout_ms`.

| Событие | Результат |
|---|---|
| Получен кадр | `KF_SDK_OK`, `frame.has_frame == 1` |
| Время ожидания истекло | `KF_SDK_OK`, `frame.has_frame == 0` |
| Поток закрыт | `KF_SDK_ERR_TIMEOUT` |
| Поток завершился из-за сбоя соединения | `KF_SDK_ERR_TRANSPORT` |
| Поток завершился с HTTP-статусом | Код статуса: `KF_SDK_ERR_NOT_FOUND` для 404, `KF_SDK_ERR_UNAUTHORISED` для 401 и 403, `KF_SDK_ERR_HTTP_STATUS` в остальных случаях. Заполняется `http_status` |
| Поток завершился штатно | `KF_SDK_ERR_TIMEOUT` |

Фасад предоставляет `kf::MatchStream`, а ABI копирует кадры в `kf_sdk_frame`. Функция `kf_sdk_stream_close` останавливает обратные вызовы. Следующий запрос кадра вернёт `KF_SDK_ERR_TIMEOUT`. Уже ожидающий запрос завершится по своему тайм-ауту.

`kf_sdk_stream_destroy` возвращается сразу. Если соединение ещё открыто, ресурсы освобождаются в фоновом потоке после того, как сервер завершит передачу.

### Обратный вызов

```c
static void on_frame(const kf_sdk_frame* frame, void* user_data) {
    printf("turn %d\n", frame->turn_number);
}

static void on_error(const kf_sdk_error* error, void* user_data) {
    fprintf(stderr, "the stream failed: %s\n", error->message);
}

kf_sdk_stream_open_cb(stream, on_frame, on_error, user_data);
```

Обработчик кадра вызывается в потоке SDK. Избегайте блокирующих операций и повторных обращений к потоку из обработчика. Функция обработки ошибок вызывается, если поток завершится со сбоем.

Оба способа можно использовать одновременно. Обработчик получает кадры, а `kf_sdk_stream_next` забирает те же кадры из очереди.

`kf_sdk_stream_close` останавливает доставку. `kf_sdk_stream_destroy` освобождает поток. Если в этот момент соединение открыто, фоновый поток сохраняет своё состояние до закрытия соединения сервером.

## Структуры данных

ABI возвращает структуры с фиксированным размещением полей. Строки представлены буферами `char`, числа — значениями `int`. Новые поля добавляются в конец структуры, чтобы сохранить совместимость с кодом, собранным для предыдущей редакции. Номер редакции можно получить через `kf_sdk_abi_version()`.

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

Перечисления `kf_sdk_direction`, `kf_sdk_main_weapon`, `kf_sdk_offhand_item` и `kf_sdk_bonus_type` имеют те же значения, что и соответствующие перечисления C++. При неизвестном значении ABI использует `0`, первый элемент перечисления. Код разбора в C++ сохраняет исходное неизвестное значение строкой.

### Счётчики элементов

Массивы имеют ограниченный размер. Соответствующий счётчик показывает число записей.

| Структура | Массив | Счётчик |
|---|---|---|
| `kf_sdk_fighter` | `active_bonuses[8][32]` | `active_bonus_count` |
| `kf_sdk_match_state` | `bonuses[16]` | `bonus_count` |
| `kf_sdk_frame` | `events[32]` | `event_count` |
| `kf_sdk_lobby_status` | `queue[8][64]` | `queue_count` |
| `kf_sdk_lobby_status` | `players[16]` | `player_count` |

Если значение длиннее своего буфера, его конец отбрасывается. Счётчик по-прежнему отражает количество записей.

## Доступ к данным через JSON

Поля структур отражают текущий формат ответа API. Для доступа к данным за пределами этих полей предусмотрено две функции.

```c
char buffer[512];
const int written = kf_sdk_match_state_to_json(&state, buffer, sizeof(buffer));
if (written > 0) {
    printf("%s\n", buffer);
}
```

`kf_sdk_frame_to_json` преобразует кадр аналогичным образом. Если буфер мал, обе функции возвращают `0`. Увеличьте буфер и повторите вызов.

## Пример бота на C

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

## Обязанности бота и ABI

- Бот реализует цикл событий и стратегию. ABI обеспечивает обмен по протоколу.
- Бот сам пишет в stdout и stderr и выбирает формат вывода.
- SDK возвращает безопасные для журнала сообщения об ошибках.
- ABI преобразует результаты `kf::Client` в структуры C. Фасад владеет сессией и UDP-транспортом.

## Известные ограничения

Имя длиннее выделенного буфера усекается без уведомления. Поля-счётчики содержат число записей. См. [состояние SDK](status.ru.md).
