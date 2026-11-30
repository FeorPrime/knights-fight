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
        src/services/AvatarService.cpp
)

target_include_directories(kf_client PRIVATE
        "${CMAKE_CURRENT_SOURCE_DIR}/include"
        "${CMAKE_CURRENT_SOURCE_DIR}/src/"
)

# The SDK carries cpr and OpenSSL as its own dependencies; the client only
# needs the JSON library for the configuration file.
target_link_libraries(kf_client PRIVATE
        kf_sdk
        nlohmann_json::nlohmann_json
)

target_compile_options(kf_client PRIVATE -Wall -Wextra -Wpedantic)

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

# Platform-specific niceties
if(MSVC)
    target_compile_options(kf_client PRIVATE /W4 /utf-8)
    target_compile_options(test_config PRIVATE /W4 /utf-8)
    target_compile_options(test_board PRIVATE /W4 /utf-8)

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
    target_compile_options(test_config PRIVATE -Wall -Wextra -Wpedantic)
    target_compile_options(test_board PRIVATE -Wall -Wextra -Wpedantic)
endif()