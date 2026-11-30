cmake_minimum_required(VERSION 3.28)
project(kf_sdk VERSION 0.1.0 LANGUAGES CXX)

set(CMAKE_CXX_STANDARD 23)
set(CMAKE_CXX_STANDARD_REQUIRED ON)
set(CMAKE_CXX_EXTENSIONS OFF)

# The static core is linked into the shared C ABI library, so everything it is
# built from has to be position independent - the fetched cpr included.
set(CMAKE_POSITION_INDEPENDENT_CODE ON)

option(KF_SDK_BUILD_TESTS "Build the kf.sdk tests" ON)

find_package(OpenSSL REQUIRED)

include(cmake/FetchDeps.cmake)

# STATIC on purpose: the core is linked into the shared C ABI library, and
# cpr's own option(BUILD_SHARED_LIBS ... ON) leaks into this directory's
# cache, so the kind has to be stated here rather than left to the default.
add_library(kf_sdk STATIC
        src/Config.cpp
        src/Enums.cpp
        src/Models.cpp
        src/crypto/Base32.cpp
        src/crypto/Base64.cpp
        src/crypto/OtpService.cpp
        src/crypto/ClientKeyManager.cpp
        src/crypto/OpensslRsaEncryptor.cpp
        src/crypto/AesGcmDecryptor.cpp
        src/crypto/JwtPayload.cpp
        src/http/CprHttpClient.cpp
        src/http/CprEventStream.cpp
        src/http/SseFrameParser.cpp
        src/http/SseOutcome.cpp
)

target_include_directories(kf_sdk PUBLIC
        "${CMAKE_CURRENT_SOURCE_DIR}/include"
)

# nlohmann-json is PUBLIC because the public headers include it - the models'
# from_json functions live in the headers - so its include directories have to
# reach the consumers. cpr is PRIVATE because no public header may include
# cpr/cpr.h: a cpr type in a public header would break every consumer.
# OpenSSL::Crypto is PUBLIC for the same reason: the crypto headers include
# <openssl/evp.h>, so a consumer of kf/sdk/crypto/*.h needs OpenSSL's headers.
target_link_libraries(kf_sdk
        PUBLIC nlohmann_json::nlohmann_json OpenSSL::Crypto
        PRIVATE OpenSSL::SSL cpr::cpr
)

if(MSVC)
    target_compile_options(kf_sdk PRIVATE /W4 /utf-8)
else()
    target_compile_options(kf_sdk PRIVATE -Wall -Wextra -Wpedantic)
endif()

# The C ABI: the shared library a bot in another language loads. Only the
# kf_sdk_* symbols are exported - everything else stays hidden, so the C++
# internals of the SDK never become part of the contract.
add_library(kf_sdk_c SHARED src/cabi/kf_sdk.cpp)

target_link_libraries(kf_sdk_c PRIVATE kf_sdk)

set_target_properties(kf_sdk_c PROPERTIES
        CXX_VISIBILITY_PRESET hidden
        VISIBILITY_INLINES_HIDDEN ON
        POSITION_INDEPENDENT_CODE ON
)

target_compile_definitions(kf_sdk_c PRIVATE KF_SDK_BUILDING_SHARED)

target_include_directories(kf_sdk_c PUBLIC
        "$<BUILD_INTERFACE:${CMAKE_CURRENT_SOURCE_DIR}/include>"
        "$<INSTALL_INTERFACE:include>"
)

if(MSVC)
    target_compile_options(kf_sdk_c PRIVATE /W4 /utf-8)
else()
    target_compile_options(kf_sdk_c PRIVATE -Wall -Wextra -Wpedantic)
endif()

if(KF_SDK_BUILD_TESTS)
    add_executable(test_sdk tests/test_sdk.cpp)
    target_link_libraries(test_sdk PRIVATE kf_sdk)
    if(MSVC)
        target_compile_options(test_sdk PRIVATE /W4 /utf-8)
    else()
        target_compile_options(test_sdk PRIVATE -Wall -Wextra -Wpedantic)
    endif()

    add_executable(test_enums tests/test_enums.cpp)
    target_link_libraries(test_enums PRIVATE kf_sdk)
    if(MSVC)
        target_compile_options(test_enums PRIVATE /W4 /utf-8)
    else()
        target_compile_options(test_enums PRIVATE -Wall -Wextra -Wpedantic)
    endif()

    add_executable(test_models tests/test_models.cpp)
    target_link_libraries(test_models PRIVATE kf_sdk)
    if(MSVC)
        target_compile_options(test_models PRIVATE /W4 /utf-8)
    else()
        target_compile_options(test_models PRIVATE -Wall -Wextra -Wpedantic)
    endif()

    add_executable(test_otp tests/test_otp.cpp)
    target_link_libraries(test_otp PRIVATE kf_sdk)
    if(MSVC)
        target_compile_options(test_otp PRIVATE /W4 /utf-8)
    else()
        target_compile_options(test_otp PRIVATE -Wall -Wextra -Wpedantic)
    endif()

    add_executable(test_sse tests/test_sse.cpp)
    target_link_libraries(test_sse PRIVATE kf_sdk)
    if(MSVC)
        target_compile_options(test_sse PRIVATE /W4 /utf-8)
    else()
        target_compile_options(test_sse PRIVATE -Wall -Wextra -Wpedantic)
    endif()

    # The source guard of the test reads the sources of the project, so the tests
    # know where they are no matter where the executable is started from.
    file(TO_CMAKE_PATH "${CMAKE_CURRENT_SOURCE_DIR}" KF_SDK_SOURCE_DIR)
    target_compile_definitions(test_sse PRIVATE KF_SDK_SOURCE_DIR="${KF_SDK_SOURCE_DIR}")

    # The C ABI is called the way a foreign language calls it: through the C
    # header of the shared library.
    add_executable(test_cabi tests/test_cabi.cpp)
    target_link_libraries(test_cabi PRIVATE kf_sdk_c)
    target_compile_definitions(test_cabi PRIVATE KF_SDK_USING_SHARED)
    if(MSVC)
        target_compile_options(test_cabi PRIVATE /W4 /utf-8)
    else()
        target_compile_options(test_cabi PRIVATE -Wall -Wextra -Wpedantic)
    endif()
endif()
