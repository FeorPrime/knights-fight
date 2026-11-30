cmake_minimum_required(VERSION 3.28)
project(kf_sdk_consumer LANGUAGES CXX)

set(CMAKE_CXX_STANDARD 23)
set(CMAKE_CXX_STANDARD_REQUIRED ON)
set(CMAKE_CXX_EXTENSIONS OFF)

find_package(kf.sdk REQUIRED)

add_executable(kf_sdk_consumer main.cpp)
target_link_libraries(kf_sdk_consumer PRIVATE kf::sdk kf::sdk_c)
