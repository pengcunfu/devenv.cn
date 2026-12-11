cmake_minimum_required(VERSION 3.22)

# Optional path to the MinGW bin directory. When using a portable toolchain
# (e.g. w64devkit) that is not on PATH, this lets gcc locate as/ld. It must be
# set before project() so compiler checks and all targets pick it up.
set(MINGW_TOOLCHAIN_BIN "" CACHE PATH "Directory containing MinGW bin tools (as.exe, ld.exe)")
if(MINGW_TOOLCHAIN_BIN)
    set(CMAKE_C_FLAGS "${CMAKE_C_FLAGS} -B${MINGW_TOOLCHAIN_BIN}")
    set(CMAKE_CXX_FLAGS "${CMAKE_CXX_FLAGS} -B${MINGW_TOOLCHAIN_BIN}")
    set(CMAKE_EXE_LINKER_FLAGS "${CMAKE_EXE_LINKER_FLAGS} -B${MINGW_TOOLCHAIN_BIN}")
    set(CMAKE_RC_FLAGS "${CMAKE_RC_FLAGS} --preprocessor=${MINGW_TOOLCHAIN_BIN}/gcc.exe --preprocessor-arg=-E --preprocessor-arg=-xc")
endif()

project(WiFiPasswordViewer VERSION 0.2.1.0 LANGUAGES C CXX)

set(CMAKE_CXX_STANDARD 20)
set(CMAKE_CXX_STANDARD_REQUIRED ON)
set(CMAKE_CXX_EXTENSIONS OFF)

if(NOT CMAKE_BUILD_TYPE)
    set(CMAKE_BUILD_TYPE Release CACHE STRING "Build type" FORCE)
endif()

add_compile_definitions(WIN32_LEAN_AND_MEAN NOMINMAX UNICODE _UNICODE
    WINVER=0x0A00 _WIN32_WINNT=0x0A00)  # Win10: GetDpiForWindow, TaskDialogIndirect, ...

set(CMAKE_RUNTIME_OUTPUT_DIRECTORY ${CMAKE_BINARY_DIR}/bin)

# ---------------------------------------------------------------------------
# Application (Win32 native controls + Common Controls 6.0)
# ---------------------------------------------------------------------------
add_executable(WiFiPasswordViewer WIN32
    src/main.cpp
    src/core/win_util.cpp
    src/core/netsh_runner.cpp
    src/core/wifi_scanner.cpp
    src/ui/app_ui.cpp
    src/resources/app.rc
)

target_include_directories(WiFiPasswordViewer PRIVATE
    ${CMAKE_CURRENT_SOURCE_DIR}/src
    ${CMAKE_CURRENT_SOURCE_DIR}/src/resources
)

target_link_libraries(WiFiPasswordViewer PRIVATE
    comctl32      # ListView / StatusBar / TaskDialog (Common Controls 6.0)
    comdlg32      # GetSaveFileNameW (export dialog)
    windowscodecs # WIC PNG encoding (screenshot)
    ole32         # COM (WIC)
    uuid          # IID_PPV_ARGS
    shell32       # ShellExecuteW (admin relaunch)
    user32
    gdi32         # fonts / PrintWindow / DIB section
)

if(MINGW)
    target_compile_options(WiFiPasswordViewer PRIVATE
        -Wall -Wextra
        -O2
        -finput-charset=UTF-8
        -fexec-charset=UTF-8
    )
    # Static CRT / libstdc++ / libgcc: the exe is shipped on its own from
    # DevEnv's bundled cache, where MinGW's bin directory is not on PATH.
    # Without these it fails to start with a missing libstdc++-6.dll error.
    target_link_options(WiFiPasswordViewer PRIVATE
        -static
        -static-libgcc
        -static-libstdc++
    )
    if(CMAKE_BUILD_TYPE STREQUAL "Release")
        target_link_options(WiFiPasswordViewer PRIVATE -s)
    endif()
endif()
