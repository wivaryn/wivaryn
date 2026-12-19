#include "common.h"

WB_EXPORT int WB_CALL wb_abi_version() { return 5; }
WB_EXPORT const char* WB_CALL wb_last_error() { return wb_error.c_str(); }

#if !defined(_WIN32)
#if defined(__linux__)
WB_EXPORT int WB_CALL wb_features() { return 16 | 32 | 64; }
#else
WB_EXPORT int WB_CALL wb_features() { return 64 | 128 | 256; }
#endif
WB_EXPORT int WB_CALL wb_app_configure(void*, const char*, const char*) {
    return fail("Local applications are not implemented on this platform.");
}
WB_EXPORT int WB_CALL wb_app_resource(void*, const char*, const char*, const unsigned char*, int) {
    return fail("Local application resources are not implemented on this platform.");
}
WB_EXPORT int WB_CALL wb_app_reply(void*, unsigned long long, const char*) {
    return fail("Local application commands are not implemented on this platform.");
}
#endif
