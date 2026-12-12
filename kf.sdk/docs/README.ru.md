# Документация kf.sdk

Библиотека C++ для работы с протоколом KnightFight.

\x60kf.sdk\x60 реализует протокол игры: типы данных сетевого формата, конфигурацию API,
криптографические операции при входе, HTTP-транспорт, поток событий, модели
состояния матча и формат пакетов UDP.

SDK предоставляет операции протокола, из которых бот собирает собственный
игровой цикл и стратегию. Правила игры реализуются на сервере.

## С чего начать

| Страница | Содержание |
|---|---|
| [Быстрый старт](getting-started.ru.md) | Сборка и подключение библиотеки, порты, запуск тестов |
| [Сборка из исходного кода](build-from-source.ru.md) | Сборка SDK из ZIP-архива под macOS, Windows и Linux |
| [Сборка из исходников](build-from-source.ru.md) | Сборка и установка SDK на macOS, Windows и Linux |
| [Фасад клиента](client.ru.md) | **\x60kf::Client\x60**: вход, лобби, матч и команды |
| [Конфигурация](configuration.ru.md) | \x60kf::Config\x60: базовый URL API и адреса конечных точек |
| [Ошибки](errors.ru.md) | \x60kf::Error\x60, \x60kf::Result<T>\x60 и коды ошибок |
| [Протокол и модели](protocol.ru.md) | Типы протокола, включая \x60kf::Command\x60, и модели состояния матча |
| [Криптография](crypto.ru.md) | Base32, Base64, TOTP, RSA, AES-GCM и субъект JWT |
| [HTTP и потоки событий](http.ru.md) | \x60kf::http::IHttpClient\x60, чтение SSE и поток событий |
| [UDP](udp.ru.md) | \x60kf::UdpPacket\x60 и транспорт UDP |
| [C ABI](c-abi.ru.md) | Динамическая библиотека для ботов на других языках |
| [Языковые обёртки](wrappers.ru.md) | Тот же ABI в Python, C#, Rust и Go |
| [Состояние SDK](status.ru.md) | Текущие возможности, ограничения и планы |
| [Руководство по SDK (PPTX, английский)](kf-sdk-usage-guide.pptx) | Обзор библиотеки и примеры кода в формате презентации |
| [Правила игры](rules.ru.md) | Ходы, снаряжение, бонусы и условия победы |
| [Презентация правил (PPTX, английский)](kf-game-rules.pptx) | Правила игры с иллюстрациями |
| [Презентация правил (PPTX, русский)](kf-game-rules.ru.pptx) | Правила игры с иллюстрациями на русском языке |
| [Руководство по SDK (PPTX, русский)](kf-sdk-usage-guide.ru.pptx) | Те же слайды и примеры кода с переводом текста |

## Возможности библиотеки

| Область | Заголовок | Что доступно |
|---|---|---|
| Ошибки | \x60kf/sdk/Error.hpp\x60 | \x60kf::Error\x60, \x60kf::Result<T>\x60, \x60kf::ErrorCode\x60 |
| Конфигурация | \x60kf/sdk/Config.hpp\x60 | \x60kf::Config\x60: базовый URL API и семь конечных точек |
| Типы протокола | \x60kf/sdk/Enums.hpp\x60 | \x60Direction\x60, \x60MainWeapon\x60, \x60OffhandItem\x60, \x60BonusType\x60, \x60Command\x60 |
| Модели | \x60kf/sdk/Models.hpp\x60 | Состояние матча, кадр событий, лобби и сессия |
| Фасад | \x60kf/sdk/Client.hpp\x60 | \x60kf::Client\x60 объединяет конфигурацию, транспорты и сессию |
| Клиенты | \x60kf/sdk/AuthClient.hpp\x60, \x60LobbyClient.hpp\x60, \x60MatchClient.hpp\x60, \x60MatchStream.hpp\x60, \x60CommandClient.hpp\x60 | Обмен при входе, длительный запрос ожидания, поток событий и подписанная команда UDP |
| Криптография | \x60kf/sdk/crypto/*.h\x60 | Base32, Base64, TOTP/HOTP, RSA-OAEP, AES-256-GCM и субъект JWT |
| HTTP | \x60kf/sdk/http/*.hpp\x60 | \x60IHttpClient\x60 / \x60CprHttpClient\x60, разбор SSE и \x60IEventStream\x60 / \x60CprEventStream\x60 |
| UDP | \x60kf/sdk/UdpPacket.hpp\x60, \x60kf/sdk/udp/*.hpp\x60 | \x60kf::UdpPacket\x60 и \x60IUdpClient\x60 / \x60UdpClient\x60 |
| C ABI | \x60kf/sdk/c/kf_sdk.h\x60 | Структуры C и функции \x60kf_sdk_*\x60 динамической библиотеки |
| Языковые обёртки | \x60kf.sdk/wrappers/\x60 | Тот же ABI в Python (\x60ctypes\x60), C# (P/Invoke), Rust (\x60libloading\x60) и Go (cgo) |

C ABI использует \x60kf::Client\x60. Для установки SDK служит команда
\x60cmake --install\x60, описанная в [«Быстром старте»](getting-started.ru.md).
Общие примеры ботов ещё не готовы. Подробности приведены на странице
[«Состояние SDK»](status.ru.md).

## Соглашения

- **C++23.** Используются \x60std::expected\x60, \x60std::span\x60, \x60std::byte\x60 и \x60std::format\x60.
- **Пространства имён.** \x60kf\x60 содержит основные типы, \x60kf::crypto\x60 — криптографические примитивы, \x60kf::http\x60 — транспорт HTTP, \x60kf::udp\x60 — транспорт UDP.
- **Исключения не выходят за пределы публичного API.** Вызовы, которые могут завершиться ошибкой, возвращают \x60kf::Result<T>\x60. Это относится и к [криптографическим примитивам](crypto.ru.md).
- **SDK ничего не пишет в stdout и stderr.** Выводом управляет вызывающий код.
- **\x60Error::message\x60 можно записывать в журнал.** В нём нет секретов, ключей OTP, JWT и расшифрованных данных.
- **Модели сохраняют строки из протокола.** Например, неизвестное SDK название оружия остаётся строкой и не вызывает ошибки разбора. См. [«Протокол и модели»](protocol.ru.md).
- **\x60cpr/cpr.h\x60 используется только в файлах реализации.** Публичные заголовки этот файл не подключают.

## Структура каталогов

```
kf.sdk/
├── include/kf/sdk/      # the public C++ API
│   ├── Error.hpp        #   the error vocabulary
│   ├── Config.hpp       #   the API URL and the endpoints
│   ├── Enums.hpp        #   the vocabulary of the wire format
│   ├── Models.hpp       #   the models of the match state
│   ├── Client.hpp       #   the facade - login once, then fight
│   ├── AuthClient.hpp   #   the encrypted handshake
│   ├── LobbyClient.hpp  #   the long poll and the queue
│   ├── MatchClient.hpp  #   the state and the stream's factory
│   ├── MatchStream.hpp  #   the frames of one match
│   ├── CommandClient.hpp#   the TOTP-signed UDP command
│   ├── UdpPacket.hpp    #   the game command packet
│   ├── crypto/          #   Base32, Base64, TOTP, RSA, AES-GCM
│   ├── http/            #   the HTTP transport and the event stream
│   ├── udp/             #   IUdpClient / UdpClient
│   └── c/               #   the C ABI - the seam for the other languages
├── src/                 # the implementation
│   └── cabi/            #   the C ABI's own translation unit
├── wrappers/            # the wrappers of the C ABI
│   ├── python/          #   the kf_sdk package, on ctypes
│   ├── dotnet/          #   the Kf.Sdk library, on P/Invoke
│   ├── rust/            #   the kf-sdk crate, on libloading
│   └── go/              #   the kfsdk module, on cgo
├── tests/               # the tests, each with its own main()
├── docs/                # this documentation
└── cmake/FetchDeps.cmake # cpr and nlohmann-json are fetched here
```

## Как проходит матч

\x60kf::Client\x60 предоставляет методы для всех этапов. Его публичные компоненты
также можно использовать напрямую в собственной схеме работы.

1. **Конфигурация.** Укажите адрес API через \x60kf::Config\x60. См. [«Конфигурация»](configuration.ru.md).
2. **Вход.** Получите публичный ключ сервера, зашифруйте запрос с помощью RSA-OAEP-SHA256, расшифруйте ответ с помощью AES-256-GCM и прочитайте ключ OTP. Используется \x60kf::AuthClient::login\x60. См. [«Фасад клиента»](client.ru.md).
3. **Лобби.** Дождитесь соперника или прочитайте состояние очереди через \x60kf::LobbyClient::join\x60 и \x60status\x60. См. [«Фасад клиента»](client.ru.md).
4. **Матч.** Прочитайте текущее состояние и следите за потоком событий через \x60kf::MatchClient\x60 и \x60kf::MatchStream\x60. См. [«Фасад клиента»](client.ru.md).
5. **Команды.** Подпишите команду с помощью TOTP и отправьте по UDP через \x60kf::CommandClient\x60. См. [«UDP»](udp.ru.md) и [«Криптография»](crypto.ru.md).

Боты на других языках вызывают функции динамической библиотеки **C ABI** и
работают со структурами C через этот интерфейс. См. [«C ABI»](c-abi.ru.md).

**Языковые обёртки** предоставляют тот же интерфейс в привычных типах Python,
C#, Rust и Go. См. [«Языковые обёртки»](wrappers.ru.md).

## Источник сведений об API

Актуальные имена и сигнатуры определяются заголовками в \x60include/kf/sdk/\x60.
Поведение определяет реализация. Известные расхождения указаны на странице
[«Состояние SDK»](status.ru.md).
