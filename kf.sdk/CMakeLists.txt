cmake_minimum_required(VERSION 3.28)
project(kf_sdk VERSION 0.1.0 LANGUAGES CXX)

set(CMAKE_CXX_STANDARD 23)
set(CMAKE_CXX_STANDARD_REQUIRED ON)
set(CMAKE_CXX_EXTENSIONS OFF)
set(CMAKE_CXX_SCAN_FOR_MODULES OFF)

# The static core is linked into the shared C ABI library, so everything it is
# built from has to be position independent - the fetched cpr included.
set(CMAKE_POSITION_INDEPENDENT_CODE ON)

option(KF_SDK_BUILD_TESTS "Build the kf.sdk tests" ON)
# The install rules and the exported package are for the SDK's own build; a
# parent project that embeds the SDK (the desktop client) does not want them.
option(KF_SDK_INSTALL "Generate the install rules for kf.sdk" ${PROJECT_IS_TOP_LEVEL})

find_package(OpenSSL REQUIRED)

include(cmake/FetchDeps.cmake)

# STATIC on purpose: the core is linked into the shared C ABI library, and
# cpr's own option(BUILD_SHARED_LIBS ... ON) leaks into this directory's
# cache, so the kind has to be stated here rather than left to the default.
add_library(kf_sdk STATIC
        src/Config.cpp
        src/Enums.cpp
        src/Models.cpp
        src/AuthClient.cpp
        src/LobbyClient.cpp
        src/MatchClient.cpp
        src/MatchStream.cpp
        src/CommandClient.cpp
        src/Client.cpp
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
        src/udp/UdpClient.cpp
)

target_include_directories(kf_sdk PUBLIC
        "$<BUILD_INTERFACE:${CMAKE_CURRENT_SOURCE_DIR}/include>"
        "$<INSTALL_INTERFACE:include>"
)

# nlohmann-json is PUBLIC because the public headers include it - the models'
# from_json functions live in the headers - so its include directories have to
# reach the consumers. cpr is PRIVATE because no public header may include
# cpr/cpr.h: a cpr type in a public header would break every consumer.
# OpenSSL::Crypto is PUBLIC for the same reason: the crypto headers include
# <openssl/evp.h>, so a consumer of kf/sdk/crypto/*.h needs OpenSSL's headers.
target_link_libraries(kf_sdk
        PUBLIC nlohmann_json::nlohmann_json OpenSSL::Crypto
        PRIVATE OpenSSL::SSL
                $<BUILD_INTERFACE:cpr::cpr>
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

# The names a consumer uses: kf::sdk and kf::sdk_c. Without these the export
# would spell them kf::kf_sdk and kf::kf_sdk_c.
set_target_properties(kf_sdk PROPERTIES EXPORT_NAME sdk)
set_target_properties(kf_sdk_c PROPERTIES EXPORT_NAME sdk_c)

set_target_properties(kf_sdk_c PROPERTIES
        CXX_VISIBILITY_PRESET hidden
        VISIBILITY_INLINES_HIDDEN ON
        POSITION_INDEPENDENT_CODE ON
)

target_compile_definitions(kf_sdk_c PRIVATE KF_SDK_BUILDING_SHARED INTERFACE KF_SDK_USING_SHARED)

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
    if(MSVC)
        target_compile_options(test_cabi PRIVATE /W4 /utf-8)
    else()
        target_compile_options(test_cabi PRIVATE -Wall -Wextra -Wpedantic)
    endif()

    # The clients of the facade. Their fakes live under tests/support, so the
    # project root is on the include path of each one.
    foreach(kf_test test_udp test_auth test_lobby test_match test_stream test_command test_client)
        add_executable(${kf_test} tests/${kf_test}.cpp)
        target_link_libraries(${kf_test} PRIVATE kf_sdk)
        target_include_directories(${kf_test} PRIVATE "${CMAKE_CURRENT_SOURCE_DIR}")
        if(MSVC)
            target_compile_options(${kf_test} PRIVATE /W4 /utf-8)
        else()
            target_compile_options(${kf_test} PRIVATE -Wall -Wextra -Wpedantic)
        endif()
    endforeach()
endif()

if(KF_SDK_INSTALL)
    include(GNUInstallDirs)
    include(CMakePackageConfigHelpers)

    # cpr installs its own config only when it uses the system libcurl.
    if(CPR_USE_SYSTEM_CURL)
        set(KF_SDK_CPR_EXPORTABLE ON)
    else()
        set(KF_SDK_CPR_EXPORTABLE OFF)
    endif()

    install(TARGETS kf_sdk kf_sdk_c
            EXPORT kf_sdk_targets
            ARCHIVE DESTINATION ${CMAKE_INSTALL_LIBDIR}
            LIBRARY DESTINATION ${CMAKE_INSTALL_LIBDIR}
            RUNTIME DESTINATION ${CMAKE_INSTALL_BINDIR}
            INCLUDES DESTINATION ${CMAKE_INSTALL_INCLUDEDIR})

    install(DIRECTORY include/ DESTINATION ${CMAKE_INSTALL_INCLUDEDIR})

    install(EXPORT kf_sdk_targets
            FILE kf.sdkTargets.cmake
            NAMESPACE kf::
            DESTINATION ${CMAKE_INSTALL_LIBDIR}/cmake/kf.sdk)

    configure_package_config_file(cmake/kf.sdkConfig.cmake.in
            "${CMAKE_CURRENT_BINARY_DIR}/kf.sdkConfig.cmake"
            INSTALL_DESTINATION ${CMAKE_INSTALL_LIBDIR}/cmake/kf.sdk)

    write_basic_package_version_file(
            "${CMAKE_CURRENT_BINARY_DIR}/kf.sdkConfigVersion.cmake"
            VERSION ${PROJECT_VERSION}
            COMPATIBILITY SameMajorVersion)

    install(FILES
            "${CMAKE_CURRENT_BINARY_DIR}/kf.sdkConfig.cmake"
            "${CMAKE_CURRENT_BINARY_DIR}/kf.sdkConfigVersion.cmake"
            DESTINATION ${CMAKE_INSTALL_LIBDIR}/cmake/kf.sdk)
endif()
