#include "os_uwp.h"
#include "display_server_uwp.h"
#include "uwp_runtime.h"
#include "core/os/main_loop.h"
#include "drivers/windows/file_access_windows.h"
#include "drivers/windows/dir_access_windows.h"
#include "drivers/windows/net_socket_winsock.h"
#include "drivers/windows/ip_windows.h"
#include "drivers/windows/thread_windows.h"
#include "main/main.h"
#include "servers/audio/audio_server.h"
#include <windows.h>
#include <bcrypt.h>
#include <direct.h>
#include <cstdlib>

static String from_wide(const std::wstring &path) { return String::utf16(reinterpret_cast<const char16_t *>(path.c_str())); }
OS_UWP::OS_UWP() {
    QueryPerformanceFrequency(reinterpret_cast<LARGE_INTEGER *>(&frequency));
    QueryPerformanceCounter(reinterpret_cast<LARGE_INTEGER *>(&start));
    DisplayServerUWP::register_driver();
    AudioDriverManager::add_driver(&audio);
}
void OS_UWP::initialize() {
    init_thread_win();
    FileAccessWindows::initialize();
    for (auto access : {FileAccess::ACCESS_RESOURCES, FileAccess::ACCESS_USERDATA, FileAccess::ACCESS_FILESYSTEM}) FileAccess::make_default<FileAccessWindows>(access);
    for (auto access : {DirAccess::ACCESS_RESOURCES, DirAccess::ACCESS_USERDATA, DirAccess::ACCESS_FILESYSTEM}) DirAccess::make_default<DirAccessWindows>(access);
    NetSocketWinSock::make_default();
    IPWindows::make_default();
}
void OS_UWP::delete_main_loop() { if (loop) { memdelete(loop); loop = nullptr; } }
void OS_UWP::finalize_core() { FileAccessWindows::finalize(); NetSocketWinSock::cleanup(); }
bool OS_UWP::_check_internal_feature_support(const String &feature) {
    return feature == "Windows" || feature == "uwp" || feature == "xbox" || feature == "s3tc" || feature == "bptc";
}
Error OS_UWP::get_entropy(uint8_t *buffer, int bytes) {
    if (bytes < 0) return ERR_INVALID_PARAMETER;
    return BCryptGenRandom(nullptr, buffer, bytes, BCRYPT_USE_SYSTEM_PREFERRED_RNG) == 0 ? OK : FAILED;
}
bool OS_UWP::has_environment(const String &key) const { return std::getenv(key.utf8().get_data()) != nullptr; }
String OS_UWP::get_environment(const String &key) const {
    const char *value = std::getenv(key.utf8().get_data());
    return value ? String::utf8(value) : String();
}
void OS_UWP::set_environment(const String &key, const String &value) const { _putenv_s(key.utf8().get_data(), value.utf8().get_data()); }
void OS_UWP::unset_environment(const String &key) const { _putenv_s(key.utf8().get_data(), ""); }
String OS_UWP::get_executable_path() const { return from_wide(UWP::installed_path()).path_join("SuperMetroidRebirth.exe"); }
String OS_UWP::get_user_data_dir() const { return from_wide(UWP::local_path()).replace_char('\\', '/'); }
Dictionary OS_UWP::get_memory_info() const {
    uint64_t used, limit;
    Dictionary info;
    if (UWP::memory_budget(used, limit)) {
        info["app_usage"] = static_cast<int64_t>(used);
        info["app_limit"] = static_cast<int64_t>(limit);
    }
    return info;
}
OS::DateTime OS_UWP::get_datetime(bool utc) const {
    SYSTEMTIME time{};
    if (utc) GetSystemTime(&time); else GetLocalTime(&time);
    return {time.wYear, static_cast<Month>(time.wMonth), static_cast<uint8_t>(time.wDay),
        static_cast<Weekday>(time.wDayOfWeek), static_cast<uint8_t>(time.wHour),
        static_cast<uint8_t>(time.wMinute), static_cast<uint8_t>(time.wSecond), false};
}
OS::TimeZoneInfo OS_UWP::get_time_zone_info() const {
    TIME_ZONE_INFORMATION info{};
    DWORD state = GetTimeZoneInformation(&info);
    if (state == TIME_ZONE_ID_INVALID) return {0, "UTC"};
    int bias = info.Bias + (state == TIME_ZONE_ID_DAYLIGHT ? info.DaylightBias : info.StandardBias);
    return {-bias, String::utf16(reinterpret_cast<const char16_t *>(state == TIME_ZONE_ID_DAYLIGHT ? info.DaylightName : info.StandardName))};
}
void OS_UWP::delay_usec(uint32_t usec) const { if (usec) Sleep((usec + 999u) / 1000u); }
uint64_t OS_UWP::get_ticks_usec() const {
    uint64_t now; QueryPerformanceCounter(reinterpret_cast<LARGE_INTEGER *>(&now));
    uint64_t elapsed = now - start;
    return (elapsed / frequency) * 1000000 + ((elapsed % frequency) * 1000000) / frequency;
}
Error OS_UWP::set_cwd(const String &path) { return _wchdir(reinterpret_cast<const wchar_t *>(path.utf16().get_data())) == 0 ? OK : ERR_CANT_OPEN; }
String OS_UWP::get_cwd() const {
    wchar_t *path = _wgetcwd(nullptr, 0);
    if (!path) return {};
    String value = String::utf16(reinterpret_cast<const char16_t *>(path));
    free(path); return value;
}
Error OS_UWP::open_dynamic_library(const String &path, void *&handle, GDExtensionData *data) {
    handle = nullptr;
    String base = from_wide(UWP::installed_path()).replace_char('\\', '/').simplify_path();
    String requested = path.replace_char('\\', '/');
    String full = (requested.is_absolute_path() ? requested : base.path_join(requested)).simplify_path();
    if (!full.to_lower().begins_with(base.to_lower() + "/")) return ERR_FILE_NO_PERMISSION;
    String relative = full.substr(base.length() + 1).replace_char('/', '\\');
    handle = LoadPackagedLibrary(reinterpret_cast<LPCWSTR>(relative.utf16().get_data()), 0);
    if (!handle) return ERR_CANT_OPEN;
    if (data && data->r_resolved_path) *data->r_resolved_path = full;
    return OK;
}
Error OS_UWP::close_dynamic_library(void *handle) { return FreeLibrary(static_cast<HMODULE>(handle)) ? OK : FAILED; }
Error OS_UWP::get_dynamic_library_symbol_handle(void *handle, const String &name, void *&symbol, bool optional) {
    symbol = reinterpret_cast<void *>(GetProcAddress(static_cast<HMODULE>(handle), name.utf8().get_data()));
    return symbol || optional ? OK : ERR_CANT_RESOLVE;
}
void OS_UWP::run() {
    if (!loop) return;
    UWP::set_suspend_callback([](bool paused) {
        MainLoop *main_loop = OS::get_singleton()->get_main_loop();
        if (main_loop) main_loop->notification(paused ? MainLoop::NOTIFICATION_APPLICATION_PAUSED : MainLoop::NOTIFICATION_APPLICATION_RESUMED);
    });
    loop->initialize();
    while (!UWP::closed()) {
        DisplayServer::get_singleton()->process_events();
        if (UWP::closed()) break;
        if (UWP::suspended() || !UWP::visible()) { Sleep(25); continue; }
        if (Main::iteration()) break;
    }
    loop->finalize();
    UWP::set_suspend_callback(nullptr);
}
