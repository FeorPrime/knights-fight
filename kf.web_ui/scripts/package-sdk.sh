#!/bin/sh
set -eu

web_dir=$(CDPATH='' cd -- "$(dirname -- "$0")/.." && pwd)
sdk_dir="$web_dir/../kf.sdk"
output="$web_dir/public/sdk"

scratch=$(mktemp -d)
trap 'rm -rf "$scratch"' EXIT
platform="$(uname -s)-$(uname -m)${KF_SDK_PLATFORM_SUFFIX:-}"
prefix="$scratch/kf-sdk-$platform"

mkdir -p "$prefix/source"
cp "$sdk_dir/CMakeLists.txt" "$prefix/source/"
cp -R "$sdk_dir/cmake" "$sdk_dir/include" "$sdk_dir/src" "$sdk_dir/tests" "$prefix/source/"
wrappers="$sdk_dir/wrappers"
mkdir -p "$prefix/source/wrappers/dotnet/Kf.Sdk" "$prefix/source/wrappers/python/src/kf_sdk"
mkdir -p "$prefix/source/wrappers/go" "$prefix/source/wrappers/rust"
cp "$wrappers/dotnet/Kf.Sdk/"*.cs "$wrappers/dotnet/Kf.Sdk/"*.csproj "$prefix/source/wrappers/dotnet/Kf.Sdk/"
cp "$wrappers/python/pyproject.toml" "$prefix/source/wrappers/python/"
cp "$wrappers/python/src/kf_sdk/"*.py "$prefix/source/wrappers/python/src/kf_sdk/"
cp "$wrappers/go/"*.go "$wrappers/go/go.mod" "$prefix/source/wrappers/go/"
cp -R "$wrappers/rust/Cargo.toml" "$wrappers/rust/Cargo.lock" "$wrappers/rust/src" "$wrappers/rust/tests" "$prefix/source/wrappers/rust/"
cp "$wrappers/README.md" "$prefix/source/wrappers/"
mkdir -p "$prefix/source/wrappers/dotnet/examples/BasicBot" "$prefix/source/wrappers/python/examples"
mkdir -p "$prefix/source/wrappers/go/examples/basic_bot" "$prefix/source/wrappers/rust/examples"
cp "$wrappers/dotnet/examples/BasicBot/"*.cs "$wrappers/dotnet/examples/BasicBot/"*.csproj "$prefix/source/wrappers/dotnet/examples/BasicBot/"
cp "$wrappers/python/examples/basic_bot.py" "$prefix/source/wrappers/python/examples/"
cp "$wrappers/go/examples/basic_bot/main.go" "$prefix/source/wrappers/go/examples/basic_bot/"
cp "$wrappers/rust/examples/basic_bot.rs" "$prefix/source/wrappers/rust/examples/"

mkdir -p "$scratch/downloads/docs"
cp "$sdk_dir"/docs/*.md "$sdk_dir"/docs/kf-sdk-usage-guide*.pptx \
    "$sdk_dir"/docs/kf-game-rules*.pptx "$scratch/downloads/docs/"
cp -R "$scratch/downloads/docs" "$prefix/"
cat > "$prefix/INSTALL.txt" <<INSTALL
KnightFight SDK for $platform

Use CMake 3.28 or later and a compatible C++23 compiler and standard library.
Install the platform's OpenSSL and libcurl development packages.
Build and install the SDK from the CMake project in source/.
See docs/build-from-source.md for macOS, Windows, and Linux commands.
See docs/build-from-source.ru.md for the Russian build guide.
Then point -DCMAKE_PREFIX_PATH to the install prefix and link kf::sdk (C++)
or kf::sdk_c (C ABI). See docs/getting-started.md for examples.
For the wrapper bot examples, see source/wrappers/README.md.
INSTALL

(cd "$scratch" && cmake -E tar cf downloads/kf-sdk.zip --format=zip "kf-sdk-$platform")
mkdir -p "$output/docs"
cp "$scratch/downloads/docs/"* "$output/docs/"
cp "$scratch/downloads/kf-sdk.zip" "$output/"
