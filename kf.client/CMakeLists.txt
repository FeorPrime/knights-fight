cmake_minimum_required(VERSION 3.28)
project(kf_client LANGUAGES CXX)

set(CMAKE_CXX_STANDARD 23)
set(CMAKE_CXX_STANDARD_REQUIRED ON)
set(CMAKE_CXX_EXTENSIONS OFF)

find_package(OpenSSL REQUIRED)

# The protocol lives in the SDK: the client keeps the CLI, the configuration,
# the board and the avatar upload. The SDK fetches cpr and nlohmann-json, so
# the client does not fetch them a second time - and because the SDK is built
# inside this tree, the fetch lands in this tree's own _deps directory.
#
# The SDK's own tests are not built here: they belong to the SDK's build
# directory. A normal variable set before add_subdirectory wins over the
# option() inside the SDK (CMP0077 NEW).
set(KF_SDK_BUILD_TESTS OFF)
add_subdirectory(${CMAKE_CURRENT_SOURCE_DIR}/../kf.sdk ${CMAKE_CURRENT_BINARY_DIR}/kf_sdk_build)


add_executable(kf_client main.cpp
        src/cli/CliApp.cpp
        src/cfg/ConfigLoader.cpp
        src/game/BoardRenderer.cpp
        src/crypto/AesGcmDecryptor.cpp
        src/crypto/Base32.cpp
        src/crypto/Base64.cpp
        src/crypto/ClientKeyManager.cpp
        src/crypto/JwtPayload.cpp
        src/crypto/OpensslRsaEncryptor.cpp
        src/crypto/OtpService.cpp
        src/services/AuthService.cpp
        src/services/AvatarService.cpp
        src/services/ChallengerService.cpp
        src/services/KeyService.cpp
        src/services/MatchService.cpp
        src/services/UdpCommandService.cpp
        src/http/CprHttpClient.cpp
        src/http/SseClient.cpp
        src/http/SseFrameParser.cpp
        src/http/SseOutcome.cpp
        src/udp/UdpClient.cpp
)

target_include_directories(kf_client PRIVATE
        "${CMAKE_CURRENT_SOURCE_DIR}/include"
        "${CMAKE_CURRENT_SOURCE_DIR}/src/"
)

# The SDK comes first on purpose: it carries cpr as a private dependency. A
# library listed *before* the one that carries it transitively reaches the
# link line twice - once directly and once through the SDK - and the linker
# warns about the duplicate. Listed *after* it, the two entries collapse into
# one, so cpr::cpr has to stay behind kf_sdk here.
target_link_libraries(kf_client PRIVATE
        kf_sdk
        OpenSSL::SSL
        OpenSSL::Crypto
        cpr::cpr
        nlohmann_json::nlohmann_json
)

add_executable(test_otp
        tests/test_otp.cpp
        src/crypto/Base32.cpp
        src/crypto/Base64.cpp
        src/crypto/OtpService.cpp
)

target_include_directories(test_otp PRIVATE
        "${CMAKE_CURRENT_SOURCE_DIR}/include"
        "${CMAKE_CURRENT_SOURCE_DIR}/src/"
)

target_link_libraries(test_otp PRIVATE
        OpenSSL::SSL
        OpenSSL::Crypto
)

add_executable(test_udp
        tests/test_udp.cpp
        src/crypto/Base32.cpp
        src/crypto/Base64.cpp
        src/crypto/OtpService.cpp
        src/services/UdpCommandService.cpp
        src/udp/UdpClient.cpp
)

target_include_directories(test_udp PRIVATE
        "${CMAKE_CURRENT_SOURCE_DIR}/include"
        "${CMAKE_CURRENT_SOURCE_DIR}/src/"
)

target_link_libraries(test_udp PRIVATE
        OpenSSL::SSL
        OpenSSL::Crypto
        nlohmann_json::nlohmann_json
        kf_sdk
)

add_executable(test_config
        tests/test_config.cpp
        src/cfg/ConfigLoader.cpp
)

target_include_directories(test_config PRIVATE
        "${CMAKE_CURRENT_SOURCE_DIR}/include"
        "${CMAKE_CURRENT_SOURCE_DIR}/src/"
)

target_link_libraries(test_config PRIVATE
        nlohmann_json::nlohmann_json
)

add_executable(test_board
        tests/test_board.cpp
        src/game/BoardRenderer.cpp
)

target_include_directories(test_board PRIVATE
        "${CMAKE_CURRENT_SOURCE_DIR}/include"
        "${CMAKE_CURRENT_SOURCE_DIR}/src/"
)

target_link_libraries(test_board PRIVATE
        nlohmann_json::nlohmann_json
        kf_sdk
)

add_executable(test_sse
        tests/test_sse.cpp
        src/http/SseFrameParser.cpp
        src/http/SseOutcome.cpp
)

target_include_directories(test_sse PRIVATE
        "${CMAKE_CURRENT_SOURCE_DIR}/include"
        "${CMAKE_CURRENT_SOURCE_DIR}/src/"
)

target_link_libraries(test_sse PRIVATE
        nlohmann_json::nlohmann_json
)

# The source guard of the test reads the sources of the project, so the tests
# know where they are no matter where the executable is started from.
file(TO_CMAKE_PATH "${CMAKE_CURRENT_SOURCE_DIR}" KF_CLIENT_SOURCE_DIR)
target_compile_definitions(test_sse PRIVATE KF_CLIENT_SOURCE_DIR="${KF_CLIENT_SOURCE_DIR}")

add_executable(test_match
        tests/test_match.cpp
        src/services/MatchService.cpp
)

target_include_directories(test_match PRIVATE
        "${CMAKE_CURRENT_SOURCE_DIR}/include"
        "${CMAKE_CURRENT_SOURCE_DIR}/src/"
)

target_link_libraries(test_match PRIVATE
        nlohmann_json::nlohmann_json
        kf_sdk
)

# Platform-specific niceties
if(MSVC)
    target_compile_options(kf_client PRIVATE /W4 /utf-8)
    target_compile_options(test_otp PRIVATE /W4 /utf-8)
    target_compile_options(test_udp PRIVATE /W4 /utf-8)
    target_compile_options(test_config PRIVATE /W4 /utf-8)
    target_compile_options(test_board PRIVATE /W4 /utf-8)
    target_compile_options(test_sse PRIVATE /W4 /utf-8)
    target_compile_options(test_match PRIVATE /W4 /utf-8)

    # cpr comes from the SDK's fetch, but vcpkg's post-link step fills the slot
    # beside the executable with the cpr.dll of its own package, which is the
    # one the loader opens. Its export table is a different build's, so the
    # loader can resolve names that our objects never promised and stops with
    # STATUS_ENTRYPOINT_NOT_FOUND before main() runs. Overwrite it with ours.
    #
    # The step only does something when cpr was built shared. The SDK's fetch
    # forces a static cpr, and an executable that links a static cpr imports
    # no cpr.dll - so there is nothing to align, and a cpr.dll left over from
    # an earlier shared build must not be copied next to it.
    add_custom_command(TARGET kf_client POST_BUILD
            COMMAND "${CMAKE_COMMAND}"
                    "-DBUILD_ROOT=${CMAKE_BINARY_DIR}"
                    "-DCONFIG=$<CONFIG>"
                    "-DCPR_LIBRARY_TYPE=$<TARGET_PROPERTY:cpr::cpr,TYPE>"
                    -P "${CMAKE_CURRENT_SOURCE_DIR}/cmake/AlignCprRuntime.cmake"
            VERBATIM)
else()
    target_compile_options(kf_client PRIVATE -Wall -Wextra -Wpedantic)
    target_compile_options(test_otp PRIVATE -Wall -Wextra -Wpedantic)
    target_compile_options(test_udp PRIVATE -Wall -Wextra -Wpedantic)
    target_compile_options(test_config PRIVATE -Wall -Wextra -Wpedantic)
    target_compile_options(test_board PRIVATE -Wall -Wextra -Wpedantic)
    target_compile_options(test_sse PRIVATE -Wall -Wextra -Wpedantic)
    target_compile_options(test_match PRIVATE -Wall -Wextra -Wpedantic)
endif()