#pragma once
#include "core/os/os.h"
#include "drivers/xaudio2/audio_driver_xaudio2.h"

class OS_UWP : public OS {
    MainLoop *loop = nullptr;
    uint64_t frequency = 1, start = 0;
    AudioDriverXAudio2 audio;
protected:
    void initialize() override;
    void initialize_joypads() override {}
    void set_main_loop(MainLoop *p_loop) override { loop = p_loop; }
    void delete_main_loop() override;
    void finalize() override { delete_main_loop(); }
    void finalize_core() override;
    bool _check_internal_feature_support(const String &p_feature) override;
public:
    OS_UWP();
    void run();
    Vector<String> get_video_adapter_driver_info() const override { return {}; }
    String get_stdin_string(int64_t = 1024) override { return {}; }
    PackedByteArray get_stdin_buffer(int64_t = 1024) override { return {}; }
    Error get_entropy(uint8_t *, int) override;
    Error execute(const String &, const List<String> &, String * = nullptr, int * = nullptr, bool = false, Mutex * = nullptr, bool = false) override { return ERR_UNAVAILABLE; }
    Error create_process(const String &, const List<String> &, ProcessID * = nullptr, bool = false) override { return ERR_UNAVAILABLE; }
    Error kill(const ProcessID &) override { return ERR_UNAVAILABLE; }
    bool is_process_running(const ProcessID &) const override { return false; }
    int get_process_exit_code(const ProcessID &) const override { return -1; }
    bool has_environment(const String &) const override;
    String get_environment(const String &) const override;
    void set_environment(const String &, const String &) const override;
    void unset_environment(const String &) const override;
    String get_name() const override { return "Windows"; }
    String get_distribution_name() const override { return "Xbox UWP"; }
    bool is_sandboxed() const override { return true; }
    String get_version() const override { return "10.0"; }
    String get_executable_path() const override;
    String get_user_data_dir() const override;
    Dictionary get_memory_info() const override;
    String get_data_path() const override { return get_user_data_dir(); }
    String get_config_path() const override { return get_user_data_dir(); }
    String get_cache_path() const override { return get_user_data_dir().path_join("cache"); }
    MainLoop *get_main_loop() const override { return loop; }
    DateTime get_datetime(bool utc = false) const override;
    TimeZoneInfo get_time_zone_info() const override;
    void delay_usec(uint32_t) const override;
    uint64_t get_ticks_usec() const override;
    Error set_cwd(const String &) override;
    String get_cwd() const override;
    Error open_dynamic_library(const String &, void *&, GDExtensionData * = nullptr) override;
    Error close_dynamic_library(void *) override;
    Error get_dynamic_library_symbol_handle(void *, const String &, void *&, bool = false) override;
};
