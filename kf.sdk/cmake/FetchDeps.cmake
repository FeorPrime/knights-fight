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

# Remember what the caller had, both as a normal variable and in the cache.
set(KF_SDK_SAVED_BUILD_SHARED_LIBS "${BUILD_SHARED_LIBS}")
if(DEFINED CACHE{BUILD_SHARED_LIBS})
    set(KF_SDK_SAVED_BUILD_SHARED_LIBS_IN_CACHE TRUE)
    set(KF_SDK_SAVED_BUILD_SHARED_LIBS_CACHE "$CACHE{BUILD_SHARED_LIBS}")
else()
    set(KF_SDK_SAVED_BUILD_SHARED_LIBS_IN_CACHE FALSE)
endif()

# cpr declares option(BUILD_SHARED_LIBS ... ON), so without this the fetched cpr
# would be a shared library and the SDK's artifacts would carry it as a runtime
# dependency instead of holding it inside. Both the normal variable and the
# cache entry are forced: a normal variable in the caller's scope would
# otherwise win over the cache entry and build cpr shared.
set(BUILD_SHARED_LIBS OFF)
set(BUILD_SHARED_LIBS OFF CACHE BOOL "" FORCE)

# The installed package must be able to find nlohmann_json in the install
# prefix. As a subproject the fetched nlohmann does not install its config
# unless JSON_Install is on - and it defaults to off.
if(KF_SDK_INSTALL)
    set(JSON_Install ON CACHE BOOL "" FORCE)
endif()

FetchContent_MakeAvailable(cpr nlohmann_json)

# Restore the caller's state exactly: the cache entry as it was - or none at
# all - and the normal variable as it was.
#
# An empty cache entry is removed rather than written back: an empty value
# swallows a later option() in the caller, so a parent that already carries
# one (the poisoned entry an earlier version of this file wrote) must be able
# to declare its own option() and have it take effect.
if(KF_SDK_SAVED_BUILD_SHARED_LIBS_IN_CACHE)
    if(NOT KF_SDK_SAVED_BUILD_SHARED_LIBS_CACHE STREQUAL "")
        set(BUILD_SHARED_LIBS "${KF_SDK_SAVED_BUILD_SHARED_LIBS_CACHE}" CACHE BOOL "" FORCE)
    else()
        unset(BUILD_SHARED_LIBS CACHE)
    endif()
else()
    unset(BUILD_SHARED_LIBS CACHE)
endif()
if(KF_SDK_SAVED_BUILD_SHARED_LIBS STREQUAL "")
    unset(BUILD_SHARED_LIBS)
else()
    set(BUILD_SHARED_LIBS "${KF_SDK_SAVED_BUILD_SHARED_LIBS}")
endif()
