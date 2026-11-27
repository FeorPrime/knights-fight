# Post-link step for Windows builds: put the cpr DLL that this project actually
# built next to the executable.
#
# The Windows loader resolves an import by the DLL's base name and takes the
# first copy it finds, which is the one sitting beside the executable. On
# Windows that slot is filled by vcpkg's post-link step, which copies whatever
# cpr.dll its package database happens to know about -- a different build from
# the one this project compiled its headers from and linked its import library
# against. When the two export tables disagree the loader stops before main()
# runs, so the binary dies with STATUS_ENTRYPOINT_NOT_FOUND and no output.
#
# Called by CMakeLists.txt as:
#   cmake -DBUILD_ROOT=<build root> -DCONFIG=<configuration> -DCPR_LIBRARY_TYPE=<cpr's kind> -P this-file
# CONFIG is empty for a single-configuration tree.
# CPR_LIBRARY_TYPE is the kind of library cpr was built as: SHARED_LIBRARY
# means there is a cpr.dll to align, STATIC_LIBRARY means there is none.
#
# Copyright 0xbro. Distributed under the MIT License.

if(NOT BUILD_ROOT)
  message(WARNING "kf_client: AlignCprRuntime.cmake needs -DBUILD_ROOT=<build root>; the import was left to whatever the package manager put beside the executable.")
  return()
endif()

# A static cpr is linked into the executable, so the executable imports no
# cpr.dll and there is nothing to align. The step does nothing then - and it
# must not do nothing only by accident: a cpr.dll left in the tree by an
# earlier shared build is a different build's, and copying it next to an
# executable that imports no cpr would only spread the confusion.
if(CPR_LIBRARY_TYPE AND NOT CPR_LIBRARY_TYPE STREQUAL "SHARED_LIBRARY")
  return()
endif()

# The cpr build tree lives in this project's own build directory: the SDK is
# built inside it and owns the fetch, so the fetch lands here too.
set(CPR_DEPS_CANDIDATES "${BUILD_ROOT}/_deps/cpr-build")

if(CONFIG)
  set(BIN_DIR "${BUILD_ROOT}/${CONFIG}")
else()
  set(BIN_DIR "${BUILD_ROOT}")
endif()

if(NOT EXISTS "${BIN_DIR}")
  # This configuration was not the one that just linked.
  return()
endif()

set(CPR_LIBRARY "")
foreach(DEPS_DIR IN LISTS CPR_DEPS_CANDIDATES)
  if(NOT EXISTS "${DEPS_DIR}")
    continue()
  endif()

  if(CONFIG)
    set(LIB_DIR "${DEPS_DIR}/cpr/${CONFIG}")
  else()
    set(LIB_DIR "${DEPS_DIR}")
  endif()

  if(EXISTS "${LIB_DIR}/cpr.dll")
    set(CPR_LIBRARY "${LIB_DIR}/cpr.dll")
    break()
  endif()

  file(GLOB_RECURSE CPR_CANDIDATES "${DEPS_DIR}/cpr.dll")
  if(NOT CPR_CANDIDATES)
    # This tree holds no DLL - a static cpr, most likely. There is nothing
    # to align.
    continue()
  endif()
  list(GET CPR_CANDIDATES 0 CPR_LIBRARY)
  break()
endforeach()

if(NOT CPR_LIBRARY)
  # No cpr DLL anywhere: a static cpr has nothing to align, and on POSIX the
  # same step is harmless. Leave the link exactly as it is.
  return()
endif()

set(IMPORT "${BIN_DIR}/cpr.dll")
if(CPR_LIBRARY STREQUAL IMPORT)
  return()
endif()
file(COPY "${CPR_LIBRARY}" DESTINATION "${BIN_DIR}")
message(STATUS "kf_client: import '${IMPORT}' now comes from the cpr built here (${CPR_LIBRARY}).")
