# Языковые обёртки

Боты на Python, C#, Rust и Go обращаются к SDK через **C ABI**. Обёртки вызывают функции `kf_sdk_*` и преобразуют результаты в типы своего языка. Благодаря этому автору бота не нужно вручную объявлять вызовы `ctypes` или `DllImport`.

| Язык | Обёртка | Основа | Тесты |
|---|---|---|---|
| Python | `kf.sdk/wrappers/python` | `ctypes` | `pytest tests` |
| C# | `kf.sdk/wrappers/dotnet` | P/Invoke | `dotnet test` |
| Rust | `kf.sdk/wrappers/rust` | FFI, написанный вручную, и `libloading` | `cargo test` |
| Go | `kf.sdk/wrappers/go` | cgo | `go test ./...` |

Реализация протокола общая для всех обёрток. Например, обёртка передаёт команду `hit_main` через ABI, а SDK кодирует её для передачи по сети.

## Общий API четырёх обёрток

Названия операций в каждом языке следуют одной схеме, поэтому перенести бота с одного языка на другой проще.

| Операция | Python | C# | Rust | Go |
|---|---|---|---|---|
| Узнать версию ABI | `abi_version()` | `Client.AbiVersion()` | `abi_version()` | `AbiVersion()` |
| Открыть клиент | `Client.open(config)` | `Client.Open(config)` | `Client::open(config)` | `Open(config)` |
| Закрыть клиент | `close()` / `with` | `Dispose()` / `using` | `Drop` | `Close()` |
| Зарегистрировать участника | `create_challenger(name, secret)` | `CreateChallenger(name, secret)` | `create_challenger(name, secret)` | `CreateChallenger(name, secret)` |
| Войти | `login(name, secret)` | `Login(name, secret)` | `login(name, secret)` | `Login(name, secret)` |
| Вступить в очередь лобби | `lobby_join()` | `LobbyJoin()` | `lobby_join()` | `LobbyJoin()` |
| Прочитать статус лобби | `lobby_status()` | `LobbyStatus()` | `lobby_status()` | `LobbyStatus()` |
| Прочитать состояние матча | `match_state(match_id)` | `MatchState(matchId)` | `match_state(match_id)` | `MatchState(matchID)` |
| Открыть поток событий | `open_stream(match_id)` | `OpenStream(matchId)` | `open_stream(match_id)` | `OpenStream(matchID)` |
| Отправить команду | `send_command(command, seq)` | `SendCommand(command, seq)` | `send_command(command, seq)` | `SendCommand(command, seq)` |
| Дождаться кадра | `stream.next(timeout_ms)` | `stream.Next(timeoutMs)` | `stream.next(timeout_ms)` | `stream.Next(timeoutMs)` |
| Подписаться на кадры | `stream.open_callback(fn)` | `stream.OpenCallback(fn)` | `stream.open_callback(fn)` | `stream.OpenCallback(fn)` |
| Преобразовать состояние в JSON | `match_state_to_json(state)` | `Client.MatchStateToJson(state)` | `match_state_to_json(&state)` | `MatchStateToJSON(state)` |
| Преобразовать кадр в JSON | `frame_to_json(frame)` | `Client.FrameToJson(frame)` | `frame_to_json(&frame)` | `FrameToJSON(frame)` |

Команды ABI — `MOVE`, `TURN_LEFT`, `TURN_RIGHT`, `HIT_MAIN`, `HIT_OFF`. Например, команда движения называется `Command.MOVE` в Python, `Command.Move` в C#, `Command::Move` в Rust и `CommandMove` в Go.

Ошибки также приходят из ABI. Python поднимает `SdkError`, C# выбрасывает `SdkException`, Rust возвращает `Err(SdkError)`, а Go возвращает `*SdkError`, реализующий `error`. Каждый объект содержит код SDK, HTTP-статус и исходное сообщение ABI. В сообщении отсутствуют секрет, исходный ключ OTP и JWT.

## Python

```shell
pip install -e kf.sdk/wrappers/python
```

Для работы достаточно стандартной библиотеки, в которую входит `ctypes`. Для тестов нужен `pytest`.

```python
from kf_sdk import Client, Command, Config

with Client.open(Config(base_url='http://localhost:5000/api')) as client:
    client.login('my-bot', 'my-secret')

    joined = client.lobby_join()
    state = client.match_state(joined.match_id)
    print(state.turn_number, state.fighter1.name, state.fighter2.name)

    client.send_command(Command.MOVE, seq=1)
```

Модели представлены классами данных. Можно читать отдельные поля, например `state.fighter1.hit_points`, или передавать объект целиком. Поля ABI типа `char[N]` преобразуются в `str`, а флаги — в `bool`.

```python
from kf_sdk import Direction, MainWeapon

print(state.fighter1.direction is Direction.NORTH)     # True
print(state.fighter1.main_weapon is MainWeapon.SWORD)  # True
```

Неизвестные SDK значения сохраняются как числа. Бот продолжит работать, даже если получит неизвестный тип оружия.

### Поток событий

```python
stream = client.open_stream(match_id)

while running:
    frame = stream.next(1000)
    if frame is None:
        continue          # the wait expired without a frame
    print(frame.turn_number, len(frame.events))
```

Метод `next` возвращает `None` по истечении времени ожидания и поднимает `SdkError` при сбое потока. Можно также подписаться на события через функцию обратного вызова.

```python
def on_frame(frame):
    print(frame.turn_number)

stream.open_callback(on_frame)
```

Функция обратного вызова выполняется в потоке SDK. Избегайте в ней блокирующих операций.

### Тесты

```shell
cd kf.sdk/wrappers/python
python3 -m pytest tests
```

## C#

Обёртка представляет собой библиотеку классов для **net10.0**.

```shell
dotnet build kf.sdk/wrappers/dotnet/Kf.Sdk/Kf.Sdk.csproj
```

Подключите проект обёртки к боту обычной ссылкой на проект.

```xml
<ProjectReference Include="..\..\kf.sdk\wrappers\dotnet\Kf.Sdk\Kf.Sdk.csproj" />
```

```csharp
using Kf.Sdk;

using var client = Client.Open(new Config { BaseUrl = "http://localhost:5000/api" });
client.Login("my-bot", "my-secret");

var joined = client.LobbyJoin();
var state = client.MatchState(joined.MatchId);
Console.WriteLine($"{state.TurnNumber} {state.Fighter1.Name} vs {state.Fighter2.Name}");

client.SendCommand(Command.Move, seq: 1);
```

Модели представлены классами со свойствами только для инициализации. Для команд и других общих значений используются перечисления.

```csharp
Console.WriteLine(state.Fighter1.Direction == Direction.North);
Console.WriteLine(state.Fighter1.MainWeapon == MainWeapon.Sword);
```

### Поток событий

```csharp
using var stream = client.OpenStream(matchId);

while (running)
{
    var frame = stream.Next(1000);
    if (frame is null)
    {
        continue;      // the wait expired without a frame
    }
    Console.WriteLine($"{frame.TurnNumber} {frame.Events.Count}");
}
```

Метод `Next` возвращает `null` по истечении времени ожидания и выбрасывает `SdkException` при сбое потока. Поддерживается также подписка через функцию обратного вызова.

```csharp
stream.OpenCallback(frame => Console.WriteLine(frame.TurnNumber));
```

### Тесты

```shell
cd kf.sdk/wrappers/dotnet
dotnet test Kf.Sdk.Tests/Kf.Sdk.Tests.csproj
```

## Rust

Крейт называется `kf-sdk`, тесты находятся в `tests/wrapper.rs`. Интерфейс FFI в `src/ffi.rs` написан вручную, поскольку bindgen был недоступен в окружении сборки. Тест сверяет размещение полей с данными компилятора C и обнаруживает несовместимое изменение заголовка до повреждения памяти.

```shell
cd kf.sdk/wrappers/rust
cargo test --offline      # or `cargo test` with network
```

```rust
use kf_sdk::{Client, Command, Config};

let client = Client::open(Config::default())?;
let _session = client.login("my-bot", "my-secret")?;

let joined = client.lobby_join()?;
let state = client.match_state(&joined.match_id)?;
println!("{} {} vs {}", state.turn_number, state.fighter1.name, state.fighter2.name);

client.send_command(Command::Move, 1)?;
```

Модели представлены структурами, а общие значения — перечислениями. Неизвестное значение остаётся доступным как `Unknown(n)`.

```rust
assert_eq!(state.fighter1.direction, Direction::North);
assert_eq!(state.fighter1.main_weapon, MainWeapon::Sword);
```

### Поток событий

```rust
let mut stream = client.open_stream(&joined.match_id)?;
while running {
    match stream.next(1000)? {
        Some(frame) => println!("{} {:?}", frame.turn_number, frame.events),
        None => continue,                 // the wait expired
    }
}
```

Метод `next` возвращает `Ok(None)` по истечении времени ожидания и `Err(SdkError)` при сбое потока. Функция обратного вызова выполняется в потоке SDK.

```rust
stream.open_callback(|frame| println!("{}", frame.turn_number));
```

При `Drop` клиент `Client` освобождает дескриптор, а `Stream` закрывает и освобождает поток. Крейт загружает библиотеку во время выполнения. Сначала проверяется `KF_SDK_LIBRARY`, затем имя библиотеки для платформы и каталог сборки SDK.

## Go

Модуль называется `kf.sdk/wrappers/go`, пакет — `kfsdk`. cgo подключает заголовок C и компонует программу с разделяемой библиотекой. Структуры Go преобразуются из структур C, поэтому размещение полей в C определяет cgo.

```shell
cd kf.sdk/wrappers/go
go test ./...

# another build:
CGO_LDFLAGS="-L/path/to/kf.sdk/build -lkf_sdk_c" go test ./...
```

```go
client, err := kfsdk.Open(kfsdk.DefaultConfig())
if err != nil {
    log.Fatal(err)
}
defer client.Close()

if _, err := client.Login("my-bot", "my-secret"); err != nil {
    log.Fatal(err)
}
joined, err := client.LobbyJoin()
state, err := client.MatchState(joined.MatchID)
fmt.Println(state.TurnNumber, state.Fighter1.Name, state.Fighter2.Name)

client.SendCommand(kfsdk.CommandMove, 1)
```

При сбое возвращается `*SdkError`, реализующий интерфейс `error`. Извлечь его можно через `errors.As`.

### Поток событий

```go
stream, err := client.OpenStream(matchID)
if err != nil {
    log.Fatal(err)
}
defer stream.Destroy()

for running {
    frame, err := stream.Next(1000)
    if err != nil {
        log.Fatal(err)
    }
    if frame == nil {
        continue          // the wait expired
    }
    fmt.Println(frame.TurnNumber, len(frame.Events))
}
```

Функция обратного вызова выполняется в потоке SDK.

```go
stream.OpenCallback(func(frame *kfsdk.Frame) {
    fmt.Println(frame.TurnNumber)
})
stream.OpenCallbackWithError(onFrame, func(err *kfsdk.SdkError) { ... })
```

`Close` останавливает доставку событий, а `Destroy` закрывает поток и освобождает его ресурсы. cgo подключает библиотеку при сборке. Путь rpath, заданный через `#cgo`, позволяет тестовой программе найти библиотеку в каталоге сборки SDK. На macOS и Linux отдельная переменная окружения для запуска не требуется. Для Windows нужна библиотека импорта, этот вариант пока не проверялся.

## Поиск библиотеки

Python, C# и Rust загружают разделяемую библиотеку во время выполнения и проверяют одни и те же места по порядку.

1. `KF_SDK_LIBRARY` — полный путь к библиотеке. Эта переменная имеет приоритет и позволяет подключить свежую сборку без изменения кода.
2. Имя библиотеки для платформы — `libkf_sdk_c.dylib`, `libkf_sdk_c.so` или `kf_sdk_c.dll`.
3. Каталог `kf.sdk/build`, найденный при поиске вверх по дереву от пакета Python, сборки C# или крейта Rust.

```shell
KF_SDK_LIBRARY=/path/to/kf.sdk/build/libkf_sdk_c.dylib python3 -m pytest tests
```

Go подключает библиотеку на этапе сборки. `#cgo LDFLAGS` указывают на `kf.sdk/build`, а rpath помогает тестовой программе найти разделяемую библиотеку. Чтобы выбрать другую сборку, задайте `CGO_LDFLAGS="-L/path/to/kf.sdk/build -lkf_sdk_c"`.

## Что проверяют тесты обёрток

Для тестов сервер не нужен. Сетевые вызовы идут на порт, который никто не слушает.

1. **`abi_version()` возвращает значение не ниже 1.**
2. **Клиент открывается и закрывается.** Конфигурация с закрытым портом позволяет открыть клиент, поскольку подключение откладывается до сетевого вызова.
3. **Сбои соединения дают код транспортной ошибки.** Вызов к `http://127.0.0.1:1` возвращает именно этот код.
4. **Размещение полей соответствует ABI.** Rust сравнивает размеры и смещения с результатами компилятора C. Go получает размещение через cgo и сверяет те же значения. Изменение заголовка обнаруживается тестом до повреждения памяти.
5. **Поля сохраняются при преобразовании в JSON и обратно.** Тест формирует состояние в обёртке, сериализует его и сверяет значения полей при чтении.
6. **Перечисления команд совпадают.** `MOVE` равен 0, `HIT_OFF` равен 4, имена соответствуют командам.
7. **Все коды статуса сопоставлены.** Каждый статус ABI представлен в перечислении обёртки.

## Обязанности бота и обёртки

- Бот сам реализует цикл событий и стратегию. Обёртка передаёт операции протоколу SDK.
- Бот выбирает формат вывода. Обёртка ничего не пишет в stdout.
- Исключение или возвращённая ошибка содержит исходное сообщение ABI.
- Имя, токен и исходный ключ OTP хранит клиент ABI. Обёртка передаёт эти данные между SDK и кодом бота.

## Известные ограничения

- **Общие примеры ботов ещё в плане.** Задача 5 предусматривает одну реализацию бота на каждом языке. Наборы тестов уже проверяют общие вызовы обёрток.
- **FFI для Rust написан вручную.** При появлении крейта bindgen был недоступен. Размещение структур из `src/ffi.rs` зафиксировано тестом. Генерация через bindgen устранила бы дублирование.
- **Ограничения ABI действуют и для обёрток.** Строка длиннее буфера усекается без уведомления. См. [справочник по C ABI](c-abi.ru.md).
