# Build the SDK from source

The ZIP contains precompiled libraries for the platform named in `INSTALL.txt`
and a standalone CMake project in `source/`. Run these commands from the
extracted ZIP directory. You need CMake 3.28 or later, Git, a C++23 compiler
and standard library with `std::expected`, OpenSSL, and libcurl. CMake fetches
the pinned cpr and nlohmann/json releases from their public repositories on
the first configure. Access to the KnightFight repository is unnecessary.

## macOS

Use a recent Xcode command-line toolchain and Homebrew.

```sh
xcode-select --install
brew install cmake openssl@3
cmake -S source -B sdk-build -DCMAKE_BUILD_TYPE=Release \
  -DOPENSSL_ROOT_DIR="$(brew --prefix openssl@3)"
cmake --build sdk-build --parallel
cmake --install sdk-build --prefix "$PWD/native-sdk"
```

Use the same OpenSSL location when configuring a consuming CMake project.

## Windows x64

Install Visual Studio 2022 with Desktop development with C++, CMake, and
[vcpkg](https://learn.microsoft.com/vcpkg/get_started/get-started-msbuild).
Set `VCPKG_ROOT` to your vcpkg directory and run from PowerShell.

```powershell
& "$env:VCPKG_ROOT/vcpkg.exe" install curl:x64-windows openssl:x64-windows --classic
cmake -S source -B sdk-build -A x64 "-DCMAKE_TOOLCHAIN_FILE=$env:VCPKG_ROOT/scripts/buildsystems/vcpkg.cmake" -DVCPKG_TARGET_TRIPLET=x64-windows
cmake --build sdk-build --config Release --parallel
cmake --install sdk-build --config Release --prefix "$PWD/native-sdk"
```

Configure consuming CMake projects with the same vcpkg toolchain and triplet.
For language wrappers, keep the SDK DLL and its runtime dependencies on the
DLL search path for the calling process:

```powershell
$env:PATH = "$PWD/native-sdk/bin;$env:VCPKG_ROOT/installed/x64-windows/bin;$env:PATH"
$env:KF_SDK_LIBRARY = "$PWD/native-sdk/bin/kf_sdk_c.dll"
```

## Linux

Install CMake, Git, a recent C++23 compiler, a build tool such as Make, and
your distribution's OpenSSL and libcurl development packages.

```sh
cmake -S source -B sdk-build -DCMAKE_BUILD_TYPE=Release
cmake --build sdk-build --parallel
cmake --install sdk-build --prefix "$PWD/native-sdk"
```

## Import the build

Configure your project with `-DCMAKE_PREFIX_PATH=/path/to/native-sdk`.

```cmake
find_package(kf.sdk CONFIG REQUIRED)
target_link_libraries(my_bot PRIVATE kf::sdk)
# For the C ABI, link kf::sdk_c instead.
```

The SDK source tests build by default. Use `-DKF_SDK_BUILD_TESTS=OFF` to
build only the libraries. See [Getting started](getting-started.md) and
[Language wrappers](wrappers.md) for API examples.
