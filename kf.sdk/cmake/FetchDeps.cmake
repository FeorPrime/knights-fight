include(FetchContent)

# Turn off quiet mode so you can see download progress
set(FETCHCONTENT_QUIET OFF)

FetchContent_Declare(
        cpr
        GIT_REPOSITORY https://github.com/libcpr/cpr.git
        GIT_TAG        1.10.5
        GIT_SHALLOW    TRUE
        GIT_PROGRESS   TRUE
)
# System libcurl is the default; a plain set() here would also shadow a
# -DCPR_USE_SYSTEM_CURL=OFF from the command line, so only fill it in when
# the caller did not choose.
if(NOT DEFINED CPR_USE_SYSTEM_CURL)
    set(CPR_USE_SYSTEM_CURL ON)
endif()

FetchContent_Declare(
        nlohmann_json
        GIT_REPOSITORY https://github.com/nlohmann/json.git
        GIT_TAG        v3.11.3
        GIT_SHALLOW    TRUE
        GIT_PROGRESS   TRUE
)

# cpr declares option(BUILD_SHARED_LIBS ... ON), so without this the fetched cpr
# would be a shared library and the SDK's artifacts would carry it as a runtime
# dependency instead of holding it inside. The value is restored right after the
# fetch, so a parent project keeps deciding the linkage of its own targets.
set(KF_SDK_SAVED_BUILD_SHARED_LIBS "${BUILD_SHARED_LIBS}")
set(BUILD_SHARED_LIBS OFF CACHE BOOL "" FORCE)

FetchContent_MakeAvailable(cpr nlohmann_json)

set(BUILD_SHARED_LIBS "${KF_SDK_SAVED_BUILD_SHARED_LIBS}" CACHE BOOL "" FORCE)
