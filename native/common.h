#pragma once
#include "include/webbrowser.h"
#include <string>

inline thread_local std::string wb_error;
inline int fail(const std::string& error) { wb_error = error; return 0; }
