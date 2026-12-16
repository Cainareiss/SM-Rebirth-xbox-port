#pragma once
#include <windows.h>

// Adapt only the signatures used by Godot's existing filesystem driver.
// All access remains subject to AppContainer permissions.
inline HANDLE uwp_create_file(LPCWSTR path, DWORD access, DWORD share,
        LPSECURITY_ATTRIBUTES security, DWORD disposition, DWORD flags, HANDLE template_file) {
    if (template_file || (flags & SECURITY_SQOS_PRESENT)) {
        SetLastError(ERROR_NOT_SUPPORTED);
        return INVALID_HANDLE_VALUE;
    }
    CREATEFILE2_EXTENDED_PARAMETERS parameters{};
    parameters.dwSize = sizeof(parameters);
    parameters.dwFileAttributes = flags & 0xffff;
    parameters.dwFileFlags = flags & 0xfff00000;
    parameters.lpSecurityAttributes = security;
    return CreateFile2(path, access, share, disposition, &parameters);
}
inline BOOL uwp_move_file(LPCWSTR from, LPCWSTR to) { return MoveFileExW(from, to, MOVEFILE_COPY_ALLOWED); }
#define CreateFileW uwp_create_file
#define MoveFileW uwp_move_file
