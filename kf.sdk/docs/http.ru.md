# Транспорт HTTP и поток событий

```cpp
#include "kf/sdk/http/IHttpClient.hpp"
#include "kf/sdk/http/CprHttpClient.hpp"
#include "kf/sdk/http/SseFrameParser.hpp"
#include "kf/sdk/http/SseOutcome.hpp"
#include "kf/sdk/http/IEventStream.hpp"
#include "kf/sdk/http/CprEventStream.hpp"
```

Пространство имён — `kf::http`.

## Транспорт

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

Интерфейс реализует класс `CprHttpClient`. Библиотека cpr используется внутри реализации.
Публичные заголовки SDK не включают `cpr/cpr.h`, поэтому приложению, использующему SDK,
заголовки cpr не нужны.

### Токен Bearer

Защищённые эндпоинты, такие как запрос с длительным ожиданием в лобби и загрузка аватара,
требуют JWT. Токен передаётся в заголовке `Authorization: Bearer <token>`.

Для анонимных запросов заголовок `Authorization` отсутствует. Аргумент по умолчанию
равен `{}`, и заголовок добавляется только при наличии токена.

```cpp
const auto response = http.get(config.lobbyStatusUrl, {});           // anonymous
const auto response = http.get(config.lobbyStatusUrl, session.jwt);  // with the token
```

### Аргумент по умолчанию в интерфейсе

В `IHttpClient::get` аргумент объявлен как `std::string_view bearerToken = {}`.
Переопределение в `CprHttpClient` не повторяет значение по умолчанию. При вызове через
конкретный тип укажите аргумент явно. Через интерфейс его можно опустить.

```cpp
kf::http::CprHttpClient cpr;

cpr.get(url);            // does NOT compile - no default on the override
cpr.get(url, {});        // compiles - the empty token
cpr.post(url, body, "application/json");          // does NOT compile
cpr.post(url, body, "application/json", {});      // compiles

const kf::http::IHttpClient& http = cpr;
http.get(url);           // compiles - the default comes from the interface
```

Сведения об этой особенности реализации приведены в [разделе о состоянии SDK](status.ru.md).

### Ответы с кодом вне диапазона 2xx

Сбой соединения возвращается как ошибка транспорта. Если же сервер ответил, функция
успешно возвращает `HttpResponse` с его кодом в поле `status`, в том числе для 404 или 503.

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

`errorCodeForStatus` преобразует статус HTTP в код SDK. Таблица соответствий и
особенность обработки 2xx описаны в [справочнике ошибок](errors.ru.md).

### Ошибки транспорта

| Сбой | Код |
|---|---|
| cpr сообщил об ошибке транспорта, например об отказе в соединении, его сбросе или сбое DNS | `Transport`, с методом и URL в сообщении |
| `std::bad_alloc` | `OutOfMemory` |
| Другой сбой | `Transport` с общим сообщением |

### Отправка POST

Метод `post` принимает тело запроса и его тип содержимого.

```cpp
const auto response = http.post(config.loginUrl, envelope, "application/json", {});
```

Метод `postMultipart` отправляет один файл как часть `multipart/form-data`. Он используется
при загрузке аватара.

```cpp
const kf::http::MultipartFile file{
    .fieldName = "file",
    .fileName = "avatar.png",
    .contentType = "image/png",
    .data = bytes,
};
const auto response = http.postMultipart(config.challengerUrl + "/" + id + "/avatar", file, session.jwt);
```

### Подмена транспорта в тесте

В тесте можно передать собственную реализацию `IHttpClient` и обойтись без сетевых запросов.

```cpp
class FakeHttpClient final : public kf::http::IHttpClient {
public:
    auto get(std::string_view, std::string_view = {}) -> kf::Result<kf::http::HttpResponse> override {
        return kf::http::HttpResponse{200, body};
    }
    // ...
};
```

## Разбор кадров SSE

Поток Server-Sent Events приходит фрагментами, границы которых произвольны. Парсер хранит
незавершённую часть последнего фрагмента до поступления остатка кадра.

```cpp
class SseFrameParser {
public:
    std::vector<std::string> feed(std::string_view chunk);
};
```

Результат определяется только входными байтами. Единственное состояние парсера —
незавершённый остаток.

```cpp
kf::http::SseFrameParser parser;
for (const auto& chunk : chunks) {
    for (const auto& frame : parser.feed(chunk)) {
        handle(frame);   // the payload of one frame
    }
}
```

- Кадр заканчивается **пустой строкой** (`\n\n`).
- Полезная нагрузка состоит из строк `data:`, соединённых переводами строки.
  Один пробел после двоеточия удаляется.
- Остальные строки, например `event:`, `id:` и комментарии, пропускаются.
- Кадры с пустой полезной нагрузкой не возвращаются.

Парсер возвращает полезную нагрузку кадра, то есть его JSON.

## Поток событий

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

`run` читает поток до его закрытия и вызывает обработчик для каждого кадра. Вызов
блокируется, пока сервер держит соединение открытым, поэтому запускайте его в отдельном потоке.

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

Обработчик выполняется **в потоке, вызвавшем `run()`**. Исключение из обработчика
перехватывается, так как раскрутка стека через вызовы библиотечного кода libcurl
на C привела бы к неопределённому поведению.

### Результат чтения

```cpp
using SseOutcome = std::expected<int, std::string>;
```

При успехе результат содержит код HTTP, полученный от сервера.

| Результат | Значение |
|---|---|
| `200` | Поток был открыт и завершился |
| `404` | Матча с этим идентификатором нет |
| Другой код | Сервер вернул этот код |
| Ошибка | Сбой транспорта, например отказ при подключении или обрыв потока |

При сбое транспорта возвращается ошибка вместо кода HTTP. libcurl сохраняет последний
код, поэтому после обрыва потока он всё ещё может сообщать `200`.

```cpp
const auto outcome = stream.run(handler);
if (!outcome) {
    // the connection died
} else if (*outcome == 404) {
    // no such match
}
```

### Сообщение о результате

```cpp
[[nodiscard]] auto describeStreamOutcome(const SseOutcome& outcome) -> std::string;
```

Функция преобразует результат в сообщение. Если поток завершился успешно, строка пуста.

| Результат | Сообщение |
|---|---|
| Ошибка транспорта | `"The stream ended: <the error>."` |
| 404 | `"There is no match with that id."` |
| Другой статус | `"The stream ended (HTTP <status>)."` |
| 200 | Пустая строка `""` |

## Полный цикл обмена

Компоненты SDK объединены в `kf::MatchClient` и `kf::MatchStream`. Через фасад они
доступны как `kf::Client::matchState` и `openStream`. Пример показывает, что происходит
внутри этих вызовов. См. [документацию фасада](client.ru.md).

```cpp
const kf::Config config;
kf::http::CprHttpClient http;

const auto response = http.get(config.matchStateUrlFor(matchId), {});
if (!response) { /* transport */ }

const auto state = kf::parseMatchStateText(response->body);
if (!state) { /* protocol */ }
```

Боты на других языках используют тот же транспорт через функции **C ABI**
`kf_sdk_client_match_state` и `kf_sdk_client_open_stream`. См.
[документацию C ABI](c-abi.ru.md).
