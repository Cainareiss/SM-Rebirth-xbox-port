// LLVM-MinGW's static libc++ uses this import for hardware_concurrency().
// Xbox has one processor group. GetSystemInfo reports processors available to
// the application and is available to UWP; do not import the desktop group API.
#include <windows.h>

static DWORD WINAPI uwp_active_processor_count(WORD group) {
    if (group != 0 && group != ALL_PROCESSOR_GROUPS) {
        SetLastError(ERROR_INVALID_PARAMETER);
        return 0;
    }
    SYSTEM_INFO info{};
    GetSystemInfo(&info);
    return info.dwNumberOfProcessors;
}

extern "C" {
DWORD(WINAPI *__imp_GetActiveProcessorCount)(WORD) = uwp_active_processor_count;
}
