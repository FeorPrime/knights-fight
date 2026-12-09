# Ошибки

Публичные вызовы, которые могут завершиться сбоем, возвращают значение или ошибку SDK. Код ошибки пригоден для программной обработки, а сообщение можно показать пользователю.

```cpp
#include "kf/sdk/Error.hpp"
```

## Типы результата и ошибки

```cpp
enum class ErrorCode {
    Ok = 0,
    Transport,        // the connection itself failed
    HttpStatus,       // the server answered with a status nobody expected
    Crypto,           // encryption, decryption or hashing failed
    Protocol,         // a payload did not match the expected shape
    Timeout,          // the server held the request past the wait
    Conflict,         // 409 - the challenger is already in a live match
    Unauthorised,     // 401 / 403
    NotFound,         // 404
    OutOfMemory,      // the SDK could not allocate
};

struct Error {
    ErrorCode code{ErrorCode::Ok};
    int httpStatus{0};
    std::string message;
};

template <class T>
using Result = std::expected<T, Error>;
```

`ErrorCode::OutOfMemory` добавлен в конец перечисления. Сохранённые ранее числовые значения кодов продолжают действовать.

## Обработка сбоя

```cpp
const auto response = http.get(url, {});
if (!response) {
    // response.error() is the Error
    report(response.error().code, response.error().httpStatus, response.error().message);
    return;
}
// response->status, response->body
```

Тип `std::expected` предоставляет `has_value()`, `value()`, `error()`, `operator*` и `operator->`. Во всех частях SDK он используется одинаково.

Два распространённых способа проверить результат

```cpp
if (!response) { /* ... */ }

const auto& body = response ? response->body : std::string{};
```

## Сообщение можно записывать в журнал

`Error::message` содержит понятный человеку текст. SDK гарантирует, что в сообщении отсутствуют секрет, исходный ключ OTP, JWT и расшифрованные данные. При ошибке протокола сообщение указывает проблемное поле.

```cpp
// The message names the field:
"The match state has no 'fighter1'."

// It does not carry the body:
std::string(2000, 'x')   // never appears in an Error::message
```

## Создание ошибки

```cpp
[[nodiscard]] inline auto makeError(ErrorCode code, std::string message, int httpStatus = 0)
    -> Error;
```

HTTP-статус необязателен. Если сбой произошёл до ответа сервера, используется `0`.

```cpp
return std::unexpected(makeError(ErrorCode::Transport, "the connection was refused"));
return std::unexpected(makeError(ErrorCode::HttpStatus, "the server answered 503", 503));
```

## Сопоставление HTTP-статуса с кодом ошибки

```cpp
[[nodiscard]] constexpr auto errorCodeForStatus(int status) -> ErrorCode;
```

| Статус | Код |
|---|---|
| 401, 403 | `Unauthorised` |
| 404 | `NotFound` |
| 408 | `Timeout` |
| 409 | `Conflict` |
| Любой другой | `HttpStatus` |

### Сначала проверьте успешные статусы 2xx

Вызов `errorCodeForStatus(200)` вернёт `HttpStatus`: функция предназначена для сопоставления статусов ошибок. Сначала проверьте, что статус выходит за пределы диапазона 2xx.

```cpp
if (response->status < 200 || response->status >= 300) {
    return std::unexpected(makeError(errorCodeForStatus(response->status),
                                     "the server answered " + std::to_string(response->status),
                                     response->status));
}
```

При прямом сопоставлении статуса 200 успешный запрос будет зарегистрирован как ошибка.

## Обработка исключений

На границе публичного API библиотека перехватывает исключения и преобразует их в коды ошибок.

```cpp
catch (const std::bad_alloc&)  -> ErrorCode::OutOfMemory
catch (...)                    -> ErrorCode::Protocol
```

Код `OutOfMemory` позволяет отдельно обработать сбой выделения памяти.

## Криптографические примитивы

Криптографические примитивы используют общие типы ошибок SDK.

```cpp
// kf/sdk/crypto/OtpService.h
[[nodiscard]] static auto generateTotp(std::string_view seed, ...)
    -> kf::Result<std::string>;
```

Это относится к `base32Decode`, `base64Decode`, `base64UrlDecode`, `ClientKeyManager`,
`OpensslRsaEncryptor`, `AesGcmDecryptor` и `extractSubject`. При сбое примитива возвращается `ErrorCode::Crypto`, при некорректной структуре JWT — `ErrorCode::Protocol`.

```cpp
const auto code = kf::crypto::OtpService::generateTotp(seed);
if (!code) {
    report(code.error().code, code.error().message);
}
```

В сообщении об ошибке отсутствуют ключевой материал, исходный ключ OTP и открытый текст.

## Коды ошибок в C ABI

Коды `kf_sdk_status` однозначно соответствуют кодам C++. Вызов C ABI заполняет структуру `kf_sdk_error`.

```c
typedef struct {
    kf_sdk_status code;
    int          http_status;
    char         message[256];
} kf_sdk_error;
```

| Код C ABI | Код C++ |
|---|---|
| `KF_SDK_OK` | `Ok` |
| `KF_SDK_ERR_TRANSPORT` | `Transport` |
| `KF_SDK_ERR_HTTP_STATUS` | `HttpStatus` |
| `KF_SDK_ERR_CRYPTO` | `Crypto` |
| `KF_SDK_ERR_PROTOCOL` | `Protocol` |
| `KF_SDK_ERR_TIMEOUT` | `Timeout` |
| `KF_SDK_ERR_CONFLICT` | `Conflict` |
| `KF_SDK_ERR_UNAUTHORISED` | `Unauthorised` |
| `KF_SDK_ERR_NOT_FOUND` | `NotFound` |
| `KF_SDK_ERR_OUT_OF_MEMORY` | `OutOfMemory` |

Сообщения C ABI также можно записывать в журнал. См. [справочник по C ABI](c-abi.ru.md).
