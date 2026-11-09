cmake_minimum_required(VERSION 3.21)
project(WPFDevelopersWebBrowser LANGUAGES CXX)
set(CMAKE_CXX_STANDARD 17)
set(CMAKE_CXX_STANDARD_REQUIRED ON)

if(WIN32)
    if(NOT DEFINED WEBVIEW2_SDK_DIR)
        message(FATAL_ERROR "Set WEBVIEW2_SDK_DIR to the restored WebView2 package's build/native directory.")
    endif()
    add_library(wpfdevelopers_webbrowser SHARED common.cpp windows.cpp application_windows.cpp tray_windows.cpp)
    target_include_directories(wpfdevelopers_webbrowser PRIVATE "${WEBVIEW2_SDK_DIR}/include")
    if(CMAKE_SYSTEM_PROCESSOR MATCHES "ARM64|aarch64" OR CMAKE_GENERATOR_PLATFORM STREQUAL "ARM64")
        set(WV2_ARCH arm64)
    elseif(CMAKE_SIZEOF_VOID_P EQUAL 8)
        set(WV2_ARCH x64)
    else()
        set(WV2_ARCH x86)
    endif()
    target_link_libraries(wpfdevelopers_webbrowser PRIVATE
        "${WEBVIEW2_SDK_DIR}/${WV2_ARCH}/WebView2LoaderStatic.lib"
        user32 ole32 oleaut32 shlwapi version shell32 gdi32 dwmapi)
    target_compile_definitions(wpfdevelopers_webbrowser PRIVATE UNICODE _UNICODE NOMINMAX)
    set_target_properties(wpfdevelopers_webbrowser PROPERTIES
        MSVC_RUNTIME_LIBRARY "MultiThreaded$<$<CONFIG:Debug>:Debug>")
elseif(APPLE)
    enable_language(OBJCXX)
    add_library(wpfdevelopers_webbrowser SHARED common.cpp macos.mm tray_macos.mm)
    target_compile_options(wpfdevelopers_webbrowser PRIVATE $<$<COMPILE_LANGUAGE:OBJCXX>:-fobjc-arc>)
    target_link_libraries(wpfdevelopers_webbrowser PRIVATE "-framework Cocoa" "-framework WebKit")
    set_target_properties(wpfdevelopers_webbrowser PROPERTIES OBJCXX_STANDARD 17)
else()
    find_package(PkgConfig REQUIRED)
    pkg_check_modules(WEBKIT REQUIRED IMPORTED_TARGET webkit2gtk-4.1 gtk+-x11-3.0)
    pkg_check_modules(APPINDICATOR REQUIRED IMPORTED_TARGET ayatana-appindicator3-0.1)
    add_library(wpfdevelopers_webbrowser SHARED common.cpp linux.cpp tray_linux.cpp)
    target_link_libraries(wpfdevelopers_webbrowser PRIVATE PkgConfig::WEBKIT PkgConfig::APPINDICATOR)
endif()

set_target_properties(wpfdevelopers_webbrowser PROPERTIES
    CXX_VISIBILITY_PRESET hidden
    VISIBILITY_INLINES_HIDDEN YES)
if(DEFINED WB_OUTPUT_DIR)
    set_target_properties(wpfdevelopers_webbrowser PROPERTIES
        RUNTIME_OUTPUT_DIRECTORY "${WB_OUTPUT_DIR}"
        LIBRARY_OUTPUT_DIRECTORY "${WB_OUTPUT_DIR}"
        RUNTIME_OUTPUT_DIRECTORY_RELEASE "${WB_OUTPUT_DIR}"
        LIBRARY_OUTPUT_DIRECTORY_RELEASE "${WB_OUTPUT_DIR}")
endif()
