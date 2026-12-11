cmake_minimum_required(VERSION 3.20)

# Temporary suite name. Rename the directory and this project later.
project(WxMedia LANGUAGES CXX RC)

set(CMAKE_CXX_STANDARD 20)
set(CMAKE_CXX_STANDARD_REQUIRED ON)
set(CMAKE_CXX_EXTENSIONS OFF)
set(CMAKE_RUNTIME_OUTPUT_DIRECTORY "${CMAKE_BINARY_DIR}/bin")
foreach(config IN ITEMS DEBUG RELEASE RELWITHDEBINFO MINSIZEREL)
    set(CMAKE_RUNTIME_OUTPUT_DIRECTORY_${config} "${CMAKE_BINARY_DIR}/bin")
endforeach()

if(MSVC)
    set(CMAKE_MSVC_RUNTIME_LIBRARY "MultiThreaded$<$<CONFIG:Debug>:Debug>")
endif()

# Shared VERSIONINFO macros (version.h at repo root).
include_directories("${CMAKE_SOURCE_DIR}")
if(CMAKE_RC_COMPILER)
    set(CMAKE_RC_FLAGS "${CMAKE_RC_FLAGS} -I \"${CMAKE_SOURCE_DIR}\"")
endif()

function(wx_set_common target)
    target_compile_features(${target} PRIVATE cxx_std_20)
    target_compile_definitions(${target} PRIVATE
        UNICODE
        _UNICODE
        WIN32_LEAN_AND_MEAN
        NOMINMAX
        WINVER=0x0A00
        _WIN32_WINNT=0x0A00
        NTDDI_VERSION=0x0A000000
    )
    if(MSVC)
        target_compile_options(${target} PRIVATE /W4 /permissive- /utf-8)
    else()
        target_compile_options(${target} PRIVATE -Wall -Wextra -Wpedantic)
    endif()
endfunction()

function(wx_link_static_runtime target)
    if(NOT MSVC)
        target_link_options(${target} PRIVATE -static -static-libgcc -static-libstdc++)
    endif()
endfunction()

add_subdirectory(libs/wxcore)
add_subdirectory(libs/wxui)
add_subdirectory(libs/wxaudio)
add_subdirectory(libs/wximage)
add_subdirectory(libs/wxvideo)
add_subdirectory(libs/wxnote)

add_subdirectory(apps/WxMusic)
add_subdirectory(apps/WxImage)
add_subdirectory(apps/WxVideo)
add_subdirectory(apps/WxNote)

add_subdirectory(tests)
