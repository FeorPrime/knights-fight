#!/bin/sh
set -eu

web_dir=$(CDPATH='' cd -- "$(dirname -- "$0")/.." && pwd)
sdk_dir="$web_dir/../kf.sdk"
output="$web_dir/public/sdk"

scratch=$(mktemp -d)
trap 'rm -rf "$scratch"' EXIT
platform="$(uname -s)-$(uname -m)${KF_SDK_PLATFORM_SUFFIX:-}"
prefix="$scratch/kf-sdk-$platform"

#cmake -S "$sdk_dir" -B "$sdk_dir/build" -DCMAKE_BUILD_TYPE=Release \
#    -DKF_SDK_INSTALL=ON -DCPR_USE_SYSTEM_CURL=ON "$@"
#cmake --build "$sdk_dir/build" --config Release --target kf_sdk kf_sdk_c --parallel 2
#cmake --install "$sdk_dir/build" --config Release --prefix "$prefix"

mkdir -p "$prefix/source"
cp "$sdk_dir/CMakeLists.txt" "$prefix/source/"
cp -R "$sdk_dir/cmake" "$sdk_dir/include" "$sdk_dir/src" "$sdk_dir/tests" "$prefix/source/"

mkdir -p "$scratch/downloads/docs"
cp "$sdk_dir"/docs/*.md "$sdk_dir"/docs/kf-sdk-usage-guide*.pptx "$scratch/downloads/docs/"
cp -R "$scratch/downloads/docs" "$prefix/"
cat > "$prefix/INSTALL.txt" <<INSTALL
KnightFight SDK for $platform

Use CMake 3.28 or later and a compatible C++23 compiler and standard library.
Install the platform's OpenSSL and libcurl development packages.
Pass this extracted directory to your project with -DCMAKE_PREFIX_PATH.
Call find_package(kf.sdk CONFIG REQUIRED) and link kf::sdk (C++) or
kf::sdk_c (C ABI). The shared library is in lib/ on Unix.
See docs/getting-started.md for examples.
To compile for your own platform, use the CMake project in source/.
See docs/build-from-source.md for macOS, Windows, and Linux commands.
INSTALL

(cd "$scratch" && cmake -E tar cf downloads/kf-sdk.zip --format=zip "kf-sdk-$platform")
mkdir -p "$output/docs"
cp "$scratch/downloads/docs/"* "$output/docs/"
cp "$scratch/downloads/kf-sdk.zip" "$output/"
