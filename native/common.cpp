#include "common.h"

WB_EXPORT int WB_CALL wb_abi_version() { return 2; }
WB_EXPORT const char* WB_CALL wb_last_error() { return wb_error.c_str(); }
