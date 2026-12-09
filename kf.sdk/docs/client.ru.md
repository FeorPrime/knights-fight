# Фасад — \x60kf::Client\x60

\x60kf::Client\x60 — точка входа для бота. Он хранит конфигурацию и сессию и управляет
двумя транспортами. Бот может один раз войти в систему и затем участвовать в матчах.

```cpp
#include "kf/sdk/Client.hpp"

int main() {
    kf::Client client{kf::Config{}};          // http://localhost:5000/api, UDP 5050

    auto login = client.login("my-bot", "my-secret");
    if (!login) {
        std::cerr << login.error().message << '\n';
        return 1;
    }

    auto joined = client.joinLobby();          // the long poll, up to 60 s
    if (!joined) { /* 408 is Timeout, 409 Conflict, ... */ }
    if (joined->matchId.empty()) { /* still waiting */ }

    auto state = client.matchState(joined->matchId);
    auto stream = client.openStream(joined->matchId);

    stream->onFrame([](const kf::MatchEventFrame& frame) {
        // frame.state is the whole board; frame.events is this turn
    });

    client.sendCommand(kf::Command::Move);
}
```

## Операции

| Вызов | Назначение |
|---|---|
| \x60createChallenger(name, secret)\x60 | Регистрирует бойца и возвращает его идентификатор |
| \x60login(name, secret)\x60 | Выполняет зашифрованный обмен и сохраняет сессию |
| \x60joinLobby(isReady = true)\x60 | Ожидает ответ сервера в режиме long polling. Значение \x60false\x60 снимает отметку о готовности |
| \x60joinLobbyWithToken(jwt, isReady)\x60 | Выполняет тот же запрос, если у вызывающего кода есть только JWT |
| \x60lobbyStatus()\x60 | Возвращает число ожидающих, очередь и сведения обо всех игроках |
| \x60matchState(matchId)\x60 | Возвращает снимок состояния матча |
| \x60openStream(matchId)\x60 | Возвращает \x60MatchStream\x60, которым владеет вызывающий код |
| \x60sendCommand(command, seq)\x60 | Отправляет одну команду от имени бойца, вошедшего в систему |
| \x60sendCommandAs(name, seedOrCode, command, seq)\x60 | Отправляет одну команду от имени указанного бойца |
| \x60session()\x60 | Предоставляет сессию последнего успешного входа |

Каждая операция возвращает \x60kf::Result<T>\x60 (\x60std::expected<T, kf::Error>\x60).
В сессии хранятся **имя** бойца, JWT и секретный ключ OTP. Для подписи
UDP-пакета используются имя и ключ OTP. Сессия также содержит UDP-хост,
полученный при входе. Фасад передаёт этот хост клиенту команд.

## Сессия

Для вызовов \x60joinLobby\x60 и \x60sendCommand\x60 нужна сессия. При её отсутствии
они возвращают \x60ErrorCode::Unauthorised\x60. Успешный вызов \x60login\x60 сохраняет
новую сессию, а при ошибке продолжает действовать предыдущая.
\x60joinLobbyWithToken\x60 принимает токен Bearer в виде аргумента. Для отметки
о готовности достаточно JWT.

## Поток событий

\x60MatchStream\x60 читает соединение Server-Sent Events в отдельном потоке и
предоставляет каждый разобранный кадр двумя способами.

- \x60onFrame(handler)\x60 вызывает обработчик в потоке чтения. Избегайте длительной блокировки в обработчике.
- \x60poll(timeout)\x60 ждёт кадр из очереди. Пустой \x60optional\x60 означает, что время ожидания истекло. Ошибка означает, что поток завершился аварийно.

\x60finished()\x60 сообщает, завершился ли поток, в том числе с ошибкой.
\x60close()\x60 останавливает его. Если чтение заблокировано в ожидании сетевых
данных, остановка может занять время до завершения передачи. Кадр с ошибкой
разбора пропускается. Текущее состояние по-прежнему можно запросить через
HTTP.

```cpp
auto stream = client.openStream(matchId);
while (true) {
    auto frame = (*stream)->poll(std::chrono::seconds(5));
    if (!frame) { std::cerr << frame.error().message; break; }
    if (!(*stream)->finished()) continue;
    break;
}
```

## Клиенты фасада

Фасад объединяет четыре публичных клиента. Их можно использовать напрямую
для собственной схемы работы.

| Клиент | Ответственность |
|---|---|
| \x60kf::AuthClient\x60 | Публичный ключ, зашифрованный конверт, сессия |
| \x60kf::LobbyClient\x60 | Длительный запрос ожидания и состояние очереди |
| \x60kf::MatchClient\x60 | Запрос состояния и создание потока событий |
| \x60kf::CommandClient\x60 | TOTP и транспорт UDP |

Для тестов в конструктор можно передать реализации \x60IHttpClient\x60 и
\x60IUdpClient\x60, имитирующие работу сети. SDK ничего не выводит, а его
сообщения не содержат секретов, ключей OTP и JWT.

После входа поле \x60udpHost\x60 сессии содержит значение \x60resultValue.udp_host\x60
из ответа API. Фасад передаёт хост клиенту UDP до вызова \x60sendCommand\x60.
Если в конфигурации бота явно задан \x60udpHost\x60, используется заданное значение.
