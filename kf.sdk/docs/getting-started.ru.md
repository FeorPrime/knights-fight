# Быстрый старт

## Требования

| Компонент | Требование |
|---|---|
| CMake | 3.28 или новее (\x60cmake_minimum_required(VERSION 3.28)\x60) |
| Компилятор C++23 | GCC 13+, Clang 16+, MSVC 19.34+ |
| OpenSSL | Системная установка (\x60find_package(OpenSSL REQUIRED)\x60). Исходники OpenSSL в SDK не включены |
| Интернет | Нужен при **первой** настройке для загрузки cpr и nlohmann-json |

## Сборка библиотеки

```shell
cmake -S kf.sdk -B kf.sdk/build -DCMAKE_BUILD_TYPE=Release
cmake --build kf.sdk/build --parallel
```

Зависимости загружаются на этапе настройки проекта.

| Зависимость | Версия | Назначение |
|---|---|---|
| [cpr](https://github.com/libcpr/cpr) | 1.10.5 | HTTP-транспорт для \x60CprHttpClient\x60 и \x60CprEventStream\x60 |
| [nlohmann-json](https://github.com/nlohmann/json) | v3.11.3 | Разбор JSON и преобразование в типы SDK |

По умолчанию \x60cpr\x60 использует **системную** libcurl. Чтобы собрать libcurl
вместе с cpr, передайте при настройке \x60-DCPR_USE_SYSTEM_CURL=OFF\x60.

SDK собирается как **статическая библиотека** \x60libkf_sdk.a\x60. Библиотека \x60cpr\x60
также собирается статически. SDK временно изменяет \x60BUILD_SHARED_LIBS\x60 на
время подключения зависимости и сразу восстанавливает значение вызывающего
проекта. Родительский проект по-прежнему может собирать динамические библиотеки.

Вместе с библиотекой C++ собирается динамическая библиотека **C ABI**:
\x60libkf_sdk_c.dylib\x60 на macOS, \x60libkf_sdk_c.so\x60 на Linux и \x60kf_sdk_c.dll\x60
на Windows. Её загружают боты, написанные на других языках. См. [«C ABI»](c-abi.ru.md).

### Параметры сборки

| Параметр | По умолчанию | Назначение |
|---|---|---|
| \x60KF_SDK_BUILD_TESTS\x60 | \x60ON\x60 | Собирает тринадцать исполняемых файлов с тестами. При использовании SDK в качестве зависимости можно задать \x60OFF\x60, как это делает настольный клиент |
| \x60KF_SDK_INSTALL\x60 | \x60ON\x60 при самостоятельной сборке SDK, \x60OFF\x60 при подключении через \x60add_subdirectory\x60 | Создаёт правила установки и экспортируемый пакет CMake |

## Подключение к своему проекту

Установите пакет и подключите его через \x60find_package\x60 либо добавьте исходники
как подпроект.

### Установка пакета

```shell
cmake -S kf.sdk -B kf.sdk/build -DCMAKE_BUILD_TYPE=Release -DCMAKE_INSTALL_PREFIX=/opt/kf-sdk
cmake --build kf.sdk/build --parallel
cmake --install kf.sdk/build
```

В каталоге установки появятся заголовочные файлы, \x60libkf_sdk.a\x60, \x60libkf_sdk_c\x60
и конфигурация пакета (\x60lib/cmake/kf.sdk/\x60). Вместе с ней устанавливаются
конфигурации зависимостей cpr и nlohmann-json.

```cmake
find_package(kf.sdk REQUIRED)            # -DCMAKE_PREFIX_PATH=/opt/kf-sdk

add_executable(my_bot src/main.cpp)
target_link_libraries(my_bot PRIVATE kf::sdk)      # the C++ library
# target_link_libraries(my_bot PRIVATE kf::sdk_c)  # the C ABI shared library
```

Именно так работает пример потребителя SDK в \x60kf.sdk/tests/consumer/\x60. С его
помощью можно проверить экспорт пакета.

```shell
cmake -S kf.sdk/tests/consumer -B kf.sdk/build/consumer -DCMAKE_PREFIX_PATH=/opt/kf-sdk
cmake --build kf.sdk/build/consumer && ./kf.sdk/build/consumer/kf_sdk_consumer
```

Экспорт пакета требует системную libcurl (\x60CPR_USE_SYSTEM_CURL=ON\x60, значение
по умолчанию). Если cURL собирается вместе с cpr, экспорт cpr недоступен и
настройка пакета останавливается с сообщением об ошибке. В этом случае
используйте \x60add_subdirectory\x60.

### Подключение как подпроекта

SDK предоставляет цель CMake. Добавьте подпроект и подключите \x60kf_sdk\x60.

```cmake
add_subdirectory(path/to/kf.sdk ${CMAKE_CURRENT_BINARY_DIR}/kf_sdk_build)

add_executable(my_bot src/main.cpp)
target_link_libraries(my_bot PRIVATE kf_sdk)
```

Вместе с \x60kf_sdk\x60 проект получает путь к заголовочным файлам и публичные
зависимости \x60nlohmann_json::nlohmann_json\x60 и \x60OpenSSL::Crypto\x60.

Если проект также использует cpr, укажите \x60kf_sdk\x60 **перед** \x60cpr::cpr\x60
в вызове \x60target_link_libraries\x60. От порядка зависит, будет ли статический
архив указан в строке компоновки один или два раза. Подробности есть
в комментарии в \x60kf.client/CMakeLists.txt\x60.

### Заголовочные файлы

```cpp
#include "kf/sdk/Error.hpp"        // kf::Error, kf::Result<T>, kf::ErrorCode
#include "kf/sdk/Config.hpp"       // kf::Config
#include "kf/sdk/Enums.hpp"        // kf::Command, kf::Direction, ...
#include "kf/sdk/Models.hpp"       // kf::MatchState, kf::MatchEventFrame, ...
#include "kf/sdk/UdpPacket.hpp"    // kf::UdpPacket
#include "kf/sdk/crypto/OtpService.h"
#include "kf/sdk/http/IHttpClient.hpp"
#include "kf/sdk/c/kf_sdk.h"       // the C ABI, for a bot in another language
```

\x60#include <kf/sdk/Models.hpp>\x60 подключает nlohmann-json, а
\x60#include <kf/sdk/crypto/ClientKeyManager.h>\x60 подключает заголовки OpenSSL.
Обе зависимости доступны через цель CMake.

## Порты

| Порт | Протокол | Назначение |
|---|---|---|
| 5000 | HTTP | API в среде разработки (\x60dotnet run --project kf.api/kf.api.csproj\x60) |
| 5050 | UDP | Протокол игровых команд для API в контейнере |
| 5051 | UDP | Протокол игровых команд для **локально запущенного** API. Для всех процессов действует единое пространство номеров портов UDP |

HTTP доступен на порту 5000. Для UDP в \x60kf::Config\x60 по умолчанию задан
порт \x605050\x60. При локальном запуске API укажите порт \x605051\x60 явно.
См. [«Конфигурация»](configuration.ru.md).

## Первый запрос

Минимальный пример читает состояние матча. Замените \x60match-id\x60 идентификатором
существующего матча.

```cpp
#include "kf/sdk/Config.hpp"
#include "kf/sdk/Models.hpp"
#include "kf/sdk/http/CprHttpClient.hpp"

#include <iostream>

int main() {
    const kf::Config config;                       // http://localhost:5000/api
    kf::http::CprHttpClient http;

    // The empty second argument is the bearer token. The default argument for
    // it lives on IHttpClient, not on CprHttpClient - see http.md.
    const auto response = http.get(config.matchStateUrlFor("match-id"), {});
    if (!response) {
        std::cerr << "no state: " << response.error().message << "\n";
        return 1;
    }

    const auto state = kf::parseMatchStateText(response->body);
    if (!state) {
        std::cerr << "bad state: " << state.error().message << "\n";
        return 1;
    }

    std::cout << "turn " << state->turnNumber
              << ", " << state->fighter1.name << " vs " << state->fighter2.name << "\n";
}
```

- HTTP-клиент возвращает \x60kf::Result<HttpResponse>\x60, а функция разбора
  возвращает \x60kf::Result<MatchState>\x60. Ошибки передаются через результат.
- URL берётся из конфигурации. Метод \x60matchStateUrlFor\x60 подставляет
  идентификатор вместо \x60{id}\x60.
- Программа сама выводит результат. SDK ничего не выводит.

## Тесты

Тесты представляют собой отдельные исполняемые файлы со своей функцией \x60main()\x60.
Они не зарегистрированы в CTest. Запускайте файлы напрямую.

```shell
./kf.sdk/build/test_sdk       # the configuration and the error vocabulary
./kf.sdk/build/test_enums     # the vocabulary of the wire format
./kf.sdk/build/test_models    # the models and the parsing
./kf.sdk/build/test_otp       # Base32, Base64 and the RFC 4226 / RFC 6238 vectors
./kf.sdk/build/test_sse       # the SSE frame parser and the stream outcome
./kf.sdk/build/test_cabi      # the C ABI, called the way a foreign language calls it
./kf.sdk/build/test_udp       # the packet and the UDP transport
./kf.sdk/build/test_auth      # the public key, the envelope and the session
./kf.sdk/build/test_lobby     # the long poll, ready/unready and the queue
./kf.sdk/build/test_match     # the state endpoint and the stream's factory
./kf.sdk/build/test_stream    # the frames, poll, callback and the end
./kf.sdk/build/test_command   # the packet, the TOTP and the send
./kf.sdk/build/test_client    # the facade - the session and the commands
```

Для проверок используется вспомогательная функция \x60check\x60, которая подсчитывает
результаты. В релизной сборке определяется \x60NDEBUG\x60, поэтому проверки через
\x60assert\x60 были бы отключены и программа могла бы сообщить об успехе без проверок.

Если SDK подключён как зависимость другого проекта, задайте \x60KF_SDK_BUILD_TESTS=OFF\x60,
чтобы исключить тесты из сборки.

## Что читать дальше

- [Конфигурация](configuration.ru.md) — адреса API
- [Ошибки](errors.ru.md) — как SDK сообщает о сбоях
- [Протокол и модели](protocol.ru.md) — типы протокола и модели данных
- [Криптография](crypto.ru.md) — примитивы для обмена при входе
- [HTTP и потоки событий](http.ru.md) — HTTP-транспорт и поток событий
- [UDP](udp.ru.md) — пакет игровой команды
- [C ABI](c-abi.ru.md) — динамическая библиотека для ботов на других языках
