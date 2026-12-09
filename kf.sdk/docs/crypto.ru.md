# Криптографические примитивы

Эти функции используются при зашифрованном обмене для входа и при подписании команд игры.

```cpp
#include "kf/sdk/crypto/Base32.h"
#include "kf/sdk/crypto/Base64.h"
#include "kf/sdk/crypto/OtpService.h"
#include "kf/sdk/crypto/ClientKeyManager.h"
#include "kf/sdk/crypto/IRsaEncryptor.h"
#include "kf/sdk/crypto/OpensslRsaEncryptor.h"
#include "kf/sdk/crypto/AesGcmDecryptor.h"
#include "kf/sdk/crypto/JwtPayload.h"
```

Пространство имён — `kf::crypto`.

> **SDK сообщает об ошибках через `kf::Result<T>`.** Ошибка криптографической операции
> соответствует `ErrorCode::Crypto`, а некорректный JWT в `extractSubject` —
> `ErrorCode::Protocol`. См. [справочник ошибок](errors.ru.md).

## Base32

```cpp
[[nodiscard]] auto base32Encode(std::span<const std::byte> in, bool pad = false) -> std::string;
[[nodiscard]] auto base32Encode(std::string_view in, bool pad = false) -> std::string;
[[nodiscard]] auto base32Decode(std::string_view in) -> std::expected<std::vector<std::byte>, std::string>;
```

```cpp
const auto encoded = kf::crypto::base32Encode("my_seed");
// "NV4V643FMVSA"
const auto padded = kf::crypto::base32Encode("my_seed", true);
// "NV4V643FMVSA===="

const auto bytes = kf::crypto::base32Decode("NV4V643FMVSA");
if (bytes) {
    // *bytes is the seed
}
```

**По умолчанию заполнение отключено.** Сервер выдаёт секретные ключи OTP в Base32 без
символов заполнения, поэтому значение по умолчанию соответствует протоколу.

## Base64

```cpp
[[nodiscard]] auto base64Encode(std::span<const std::byte> in) -> std::string;
[[nodiscard]] auto base64Encode(std::string_view in) -> std::string;
[[nodiscard]] auto base64Decode(std::string_view in) -> std::expected<std::vector<std::byte>, std::string>;
[[nodiscard]] auto base64UrlDecode(std::string_view in) -> std::expected<std::string, std::string>;
```

Для JWT применяется вариант `base64UrlDecode`. В нём символы `-` и `_` заменяют
`+` и `/`. Функция возвращает декодированный текст JSON.

```cpp
const auto payload = kf::crypto::base64UrlDecode(jwtPayloadPart);
if (payload) {
    const auto json = nlohmann::json::parse(*payload);
}
```

## Одноразовые коды OTP

```cpp
enum class OtpHashAlgorithm { Sha1, Sha256, Sha512 };

class OtpService {
public:
    static constexpr int DEFAULT_DIGITS = 6;
    static constexpr int DEFAULT_STEP_SECONDS = 30;

    [[nodiscard]] static auto resolveSeedBytes(std::string_view seed) -> std::vector<std::byte>;

    [[nodiscard]] static auto generateHotp(std::span<const std::byte> seedBytes, uint64_t counter,
                                           int digits = DEFAULT_DIGITS,
                                           OtpHashAlgorithm algorithm = OtpHashAlgorithm::Sha1)
        -> std::expected<std::string, std::string>;
    [[nodiscard]] static auto generateHotp(std::string_view seed, uint64_t counter, ...)
        -> std::expected<std::string, std::string>;

    [[nodiscard]] static auto generateTotp(std::span<const std::byte> seedBytes,
                                            std::optional<int64_t> unixSeconds = std::nullopt,
                                            int stepSeconds = DEFAULT_STEP_SECONDS,
                                            int digits = DEFAULT_DIGITS,
                                            OtpHashAlgorithm algorithm = OtpHashAlgorithm::Sha1)
        -> std::expected<std::string, std::string>;
    [[nodiscard]] static auto generateTotp(std::string_view seed, ...)
        -> std::expected<std::string, std::string>;
};
```

### Секретный ключ

`resolveSeedBytes` преобразует выданный сервером секретный ключ в байты, которые нужны
для вычисления HMAC. Форматы проверяются в следующем порядке.

1. **Base32** — формат секретных ключей OTP.
2. **Base64** — запасной вариант.
3. **Исходные байты строки**, если декодировать её не удалось.

Для пустого ключа возвращается пустой вектор, и любой вызов `generate*` завершается
ошибкой `"Seed cannot be empty or invalid"`.

### HOTP и TOTP

`generateHotp` вычисляет код на основе счётчика по RFC 4226. `generateTotp`
вычисляет код по RFC 6238 для временного интервала длиной `stepSeconds`.

```cpp
// The code for the current moment.
const auto code = kf::crypto::OtpService::generateTotp(seed);
if (code) {
    packet.otpCode = *code;
}
```

По умолчанию используются параметры RFC: **6 цифр, шаг в 30 секунд и SHA-1**.
Также поддерживаются SHA-256 и SHA-512. Для SHA-256 передайте `OtpHashAlgorithm::Sha256`.

В тестах можно передать фиксированное время.

```cpp
const auto code = kf::crypto::OtpService::generateTotp(seed, 1'700'000'000);
```

`generateTotp` принимает секретный ключ как строку или готовый массив байтов. В первом
случае функция сама декодирует строку.

## Пара ключей клиента

```cpp
class ClientKeyManager {
public:
    ClientKeyManager();
    ~ClientKeyManager();
    ClientKeyManager(const ClientKeyManager&) = delete;
    ClientKeyManager& operator=(const ClientKeyManager&) = delete;

    auto generate() -> std::expected<void, std::string>;
    [[nodiscard]] auto getPublicKeyPem() const -> std::string;
    [[nodiscard]] auto decrypt(std::span<const std::byte> ciphertext)
        -> std::expected<std::vector<std::byte>, std::string>;
};
```

Клиент создаёт собственную пару ключей RSA и передаёт публичный ключ серверу.
Сервер шифрует ответ этим ключом, и клиент получает данные сессии без обратной
передачи секрета по сети.

```cpp
kf::crypto::ClientKeyManager keys;
if (const auto generated = keys.generate(); !generated) {
    std::cerr << generated.error().message << "\n";
    return;
}

const std::string pem = keys.getPublicKeyPem();   // send this to the server
```

`generate()` создаёт **2048-битную** пару ключей RSA. `getPublicKeyPem()` возвращает
публичный ключ в формате PEM. `decrypt()` расшифровывает данные закрытым ключом
с помощью **RSA-OAEP-SHA256**.

Класс владеет ключом OpenSSL и удаляет конструктор копирования.

## Шифрование публичным ключом сервера

```cpp
class IRsaEncryptor {
public:
    virtual auto loadPublicKeyPem(std::string_view pem) -> std::expected<void, std::string> = 0;
    [[nodiscard]] virtual auto encrypt(std::span<const std::byte> plaintext)
        -> std::expected<std::vector<std::byte>, std::string> = 0;
};

class OpensslRsaEncryptor final : public IRsaEncryptor { /* ... */ };
```

```cpp
const auto keyResponse = http.get(config.publicKeyUrl, {});
if (!keyResponse) { /* ... */ }

kf::crypto::OpensslRsaEncryptor encryptor;
if (const auto loaded = encryptor.loadPublicKeyPem(keyResponse->body); !loaded) {
    std::cerr << loaded.error().message << "\n";
    return;
}

const auto envelope = encryptor.encrypt(payloadBytes);
if (envelope) {
    // *envelope is the encrypted body, base64-encoded for the JSON request
}
```

Серверный `CryptoService` ожидает **RSA-OAEP** с **SHA-256** для хеша OAEP и для MGF1.

`IRsaEncryptor` задаёт интерфейс, который реализует `OpensslRsaEncryptor`. В тестах
можно подставить свою реализацию.

## Расшифровка ответа

```cpp
class AesGcmDecryptor {
public:
    [[nodiscard]] static auto decrypt(std::span<const std::byte> key,
                                      std::span<const std::byte> nonce,
                                      std::span<const std::byte> ciphertext,
                                      std::span<const std::byte> tag)
        -> std::expected<std::string, std::string>;
};
```

Используется **AES-256-GCM**. Размеры параметров фиксированы, и их соблюдение
должен проверить вызывающий код.

| Аргумент | Размер |
|---|---|
| `key` | 32 байта |
| `nonce` | 12 байт |
| `tag` | 16 байт |
| `ciphertext` | Любой |

Функция возвращает расшифрованный текст.

## Субъект JWT

```cpp
[[nodiscard]] auto extractSubject(std::string_view jwt) -> std::expected<long, std::string>;
```

Функция читает поле `sub`. Это идентификатор участника, для которого выпущен токен.
Допустимы число и строка с числом. Остальные значения приводят к ошибке.

```cpp
const auto subject = kf::crypto::extractSubject(jwt);
if (subject) {
    // *subject is the challenger's id
}
```

Полезная нагрузка JWT закодирована в base64url. Её декодирует `base64UrlDecode`.

## Последовательность входа

`kf::AuthClient::login` выполняет все шаги входа. Через фасад используется
`kf::Client::login`. См. [документацию фасада](client.ru.md).

1. `GET /auth/public-key` возвращает публичный ключ сервера в формате PEM.
2. `OpensslRsaEncryptor::loadPublicKeyPem` загружает этот ключ.
3. `OpensslRsaEncryptor::encrypt` шифрует тело JSON по RSA-OAEP-SHA256.
4. `POST /auth/login` передаёт зашифрованное тело, ключ AES и одноразовое значение nonce.
5. `AesGcmDecryptor::decrypt` извлекает имя, JWT и секретный ключ OTP из ответа.
6. `extractSubject` извлекает идентификатор участника из токена.

**Не записывайте расшифрованные данные сессии в журнал.** В них содержатся JWT
и секретный ключ OTP.
