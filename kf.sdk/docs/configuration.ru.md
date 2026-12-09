# Конфигурация

\x60kf::Config\x60 задаёт адреса HTTP API и игрового протокола UDP.

```cpp
#include "kf/sdk/Config.hpp"
```

## Структура

```cpp
struct Config {
    std::string udpHost{"127.0.0.1"};
    int udpPort{5050};

    std::string publicKeyUrl;
    std::string loginUrl;
    std::string challengerUrl;
    std::string lobbyUrl;
    std::string lobbyStatusUrl;
    std::string matchStateUrl;   // holds the literal "{id}"
    std::string matchStreamUrl;  // holds the literal "{id}"

    Config();
    explicit Config(std::string baseUrl);
    [[nodiscard]] auto baseUrl() const -> const std::string&;
    void setBaseUrl(std::string baseUrl);
    [[nodiscard]] auto matchStateUrlFor(const std::string& matchId) const -> std::string;
    [[nodiscard]] auto matchStreamUrlFor(const std::string& matchId) const -> std::string;
};
```

## Значения по умолчанию

Конструктор по умолчанию формирует адреса всех конечных точек из базового URL
среды разработки \x60http://localhost:5000/api\x60.

| Поле | Значение по умолчанию |
|---|---|
| \x60udpHost\x60 | \x60127.0.0.1\x60 |
| \x60udpPort\x60 | \x605050\x60 |
| \x60publicKeyUrl\x60 | \x60http://localhost:5000/api/auth/public-key\x60 |
| \x60loginUrl\x60 | \x60http://localhost:5000/api/auth/login\x60 |
| \x60challengerUrl\x60 | \x60http://localhost:5000/api/challenger\x60 |
| \x60lobbyUrl\x60 | \x60http://localhost:5000/api/lobby\x60 |
| \x60lobbyStatusUrl\x60 | \x60http://localhost:5000/api/lobby/status\x60 |
| \x60matchStateUrl\x60 | \x60http://localhost:5000/api/match/{id}/state\x60 |
| \x60matchStreamUrl\x60 | \x60http://localhost:5000/api/match/{id}/stream\x60 |

SDK использует маршруты сервера, определённые в
\x60kf.api/Infrastructure/ApiMap.cs\x60.

## Изменение базового URL

Поле \x60baseUrl_\x60 закрыто, а \x60baseUrl()\x60 предназначен для чтения. Все адреса
зависят от базового URL. Метод \x60setBaseUrl()\x60 при его смене заново формирует
адреса всех конечных точек.

```cpp
kf::Config config;                  // http://localhost:5000/api
config.setBaseUrl("https://game.example.com/api");
config.baseUrl();                   // "https://game.example.com/api"
config.matchStateUrl;               // "https://game.example.com/api/match/{id}/state"
```

Базовый URL можно передать и в конструктор.

```cpp
const kf::Config config("https://game.example.com/api");
```

## Переопределение отдельных адресов

Все семь полей доступны для записи. Например, настольный клиент поддерживает
переопределение отдельных адресов через параметры \x60--login-url\x60,
\x60--match-state-url\x60 и другие.

```cpp
kf::Config config;
config.matchStateUrl = "https://game.example.com/api/v2/match/{id}/state";
```

- **Указывайте шаблон \x60{id}\x60 буквально.** Методы \x60matchStateUrlFor\x60 и
  \x60matchStreamUrlFor\x60 подставят вместо него идентификатор. URL без шаблона
  возвращается без изменений.
- **Запись в поле меняет только его.** Вызов \x60setBaseUrl\x60 формирует все
  адреса заново.

## Шаблон \x60{id}\x60

\x60matchStateUrlFor\x60 и \x60matchStreamUrlFor\x60 подставляют идентификатор напрямую.

```cpp
const kf::Config config;
config.matchStateUrlFor("11111111-2222-3333-4444-555555555555");
// "http://localhost:5000/api/match/11111111-2222-3333-4444-555555555555/state"
config.matchStreamUrlFor("abc");
// "http://localhost:5000/api/match/abc/stream"
```

Здесь обходятся без \x60std::format\x60: для него \x60{id}\x60 был бы недопустимым
именованным аргументом, что привело бы к исключению.

## Порт UDP

По умолчанию \x60udpPort\x60 равен **5050**. Этот порт слушает API в контейнере.
Для **локального запуска** API используется **5051**, поскольку порт 5050
может быть занят другим процессом, например системной службой Windows.

```cpp
kf::Config config;
config.udpHost = "127.0.0.1";
config.udpPort = 5051;              // a locally started API
```

Этот порт использует клиент UDP-команд. Возможности клиента описаны
в разделе [«Состояние SDK»](status.ru.md).

## Требования к базовому URL

- **Передавайте адрес без завершающего слеша.** SDK не нормализует базовый URL.
  При вызове \x60Config("http://localhost:5000/api/")\x60 адрес входа получится
  с двойным слешем: \x60http://localhost:5000/api//auth/login\x60.
- **Указывайте корневой адрес API с суффиксом \x60/api\x60.** От него строятся
  адреса конечных точек.
