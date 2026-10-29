#pragma once
#include <windows.h>
#include <string>

inline std::wstring wide(const char* value) {
    const int size = MultiByteToWideChar(CP_UTF8, 0, value, -1, nullptr, 0);
    std::wstring result(size, L'\0');
    MultiByteToWideChar(CP_UTF8, 0, value, -1, result.data(), size);
    result.resize(size - 1);
    return result;
}

inline std::string utf8(const wchar_t* value) {
    if (!value) return {};
    const int size = WideCharToMultiByte(CP_UTF8, 0, value, -1, nullptr, 0, nullptr, nullptr);
    std::string result(size, '\0');
    WideCharToMultiByte(CP_UTF8, 0, value, -1, result.data(), size, nullptr, nullptr);
    result.resize(size - 1);
    return result;
}

inline std::string hresult(const char* operation, HRESULT hr) {
    return std::string(operation) + " failed (HRESULT " + std::to_string(static_cast<long>(hr)) + ").";
}
