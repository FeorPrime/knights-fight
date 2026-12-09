# Сборка SDK из исходного кода

ZIP-архив содержит самостоятельный проект CMake в каталоге \x60source/\x60. Выполняйте команды из
каталога, куда распакован архив. Вам понадобятся CMake 3.28 или новее, Git,
компилятор C++23 и стандартная библиотека с поддержкой \x60std::expected\x60, а также
OpenSSL и libcurl. При первой настройке CMake скачивает закреплённые версии cpr
и nlohmann/json из их публичных репозиториев. Доступ к репозиторию KnightFight
для сборки не требуется.

## macOS

Используйте актуальные инструменты командной строки Xcode и Homebrew.

```sh
xcode-select --install
brew install cmake openssl@3
cmake -S source -B sdk-build -DCMAKE_BUILD_TYPE=Release \
  -DOPENSSL_ROOT_DIR="$(brew --prefix openssl@3)"
cmake --build sdk-build --parallel
cmake --install sdk-build --prefix "$PWD/native-sdk"
```

При настройке проекта, который использует SDK через CMake, укажите тот же путь
к OpenSSL.

## Windows x64

Установите Visual Studio 2022 с рабочей нагрузкой «Разработка классических
приложений на C++», CMake и [vcpkg](https://learn.microsoft.com/vcpkg/get_started/get-started-msbuild).
Задайте в \x60VCPKG_ROOT\x60 путь к каталогу vcpkg и выполните команды в PowerShell.

```powershell
& "$env:VCPKG_ROOT/vcpkg.exe" install curl:x64-windows openssl:x64-windows --classic
cmake -S source -B sdk-build -A x64 "-DCMAKE_TOOLCHAIN_FILE=$env:VCPKG_ROOT/scripts/buildsystems/vcpkg.cmake" -DVCPKG_TARGET_TRIPLET=x64-windows
cmake --build sdk-build --config Release --parallel
cmake --install sdk-build --config Release --prefix "$PWD/native-sdk"
```

Настраивайте проекты, которые используют SDK через CMake, с тем же набором
инструментов vcpkg и тем же триплетом. Для языковых обёрток добавьте DLL SDK и
её зависимости в путь поиска DLL вызывающего процесса.

```powershell
$env:PATH = "$PWD/native-sdk/bin;$env:VCPKG_ROOT/installed/x64-windows/bin;$env:PATH"
$env:KF_SDK_LIBRARY = "$PWD/native-sdk/bin/kf_sdk_c.dll"
```

## Linux

Установите CMake, Git, актуальный компилятор C++23, инструмент сборки вроде Make
и пакеты разработки OpenSSL и libcurl из своего дистрибутива.

```sh
cmake -S source -B sdk-build -DCMAKE_BUILD_TYPE=Release
cmake --build sdk-build --parallel
cmake --install sdk-build --prefix "$PWD/native-sdk"
```

## Подключение собранного SDK

При настройке своего проекта задайте \x60-DCMAKE_PREFIX_PATH=/path/to/native-sdk\x60.

```cmake
find_package(kf.sdk CONFIG REQUIRED)
target_link_libraries(my_bot PRIVATE kf::sdk)
# For the C ABI, link kf::sdk_c instead.
```

По умолчанию вместе с SDK собираются тесты. Чтобы собрать только библиотеки,
передайте \x60-DKF_SDK_BUILD_TESTS=OFF\x60. Примеры использования API есть на
страницах [«Быстрый старт»](getting-started.ru.md) и [«Языковые обёртки»](wrappers.ru.md).
