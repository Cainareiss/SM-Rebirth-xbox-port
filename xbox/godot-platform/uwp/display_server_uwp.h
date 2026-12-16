#pragma once
#include "servers/display/display_server_headless.h"
#include "servers/rendering/rendering_device.h"
#include "drivers/d3d12/rendering_context_driver_d3d12.h"

// Reuse the no-native-dialog/no-subwindow implementations. The headless factory
// is never called: this class creates the real RenderingDevice and RD compositor.
class DisplayServerUWP : public DisplayServerHeadless {
    GDSOFTCLASS(DisplayServerUWP, DisplayServerHeadless);
    RenderingContextDriverD3D12 *context = nullptr;
    RenderingDevice *device = nullptr;
    Size2i extent{1920, 1080};
    ObjectID attached;
    Callable rect_callback, event_callback;
    uintptr_t pad_identity = 0;
    bool has_surface = false, has_screen = false, focused = false, close_sent = false;
    static Vector<String> drivers();
    static DisplayServer *create(const String &, DisplayServerEnums::WindowMode, DisplayServerEnums::VSyncMode,
            uint32_t, const Vector2i *, const Vector2i &, int, DisplayServerEnums::Context, int64_t, Error &);
    void poll_pad();
public:
    static void register_driver();
    DisplayServerUWP(DisplayServerEnums::VSyncMode p_vsync, Error &r_error);
    ~DisplayServerUWP();
    String get_name() const override { return "uwp"; }
    void process_events() override;
    int get_screen_count() const override { return 1; }
    Size2i screen_get_size(int = DisplayServerEnums::SCREEN_OF_MAIN_WINDOW) const override { return extent; }
    Rect2i screen_get_usable_rect(int = DisplayServerEnums::SCREEN_OF_MAIN_WINDOW) const override { return Rect2i(Point2i(), extent); }
    Vector<DisplayServerEnums::WindowID> get_window_list() const override { return {DisplayServerEnums::MAIN_WINDOW_ID}; }
    DisplayServerEnums::WindowID create_sub_window(DisplayServerEnums::WindowMode, DisplayServerEnums::VSyncMode,
            uint32_t, const Rect2i & = Rect2i(), bool = false, DisplayServerEnums::WindowID = DisplayServerEnums::INVALID_WINDOW_ID) override { return DisplayServerEnums::INVALID_WINDOW_ID; }
    void window_attach_instance_id(ObjectID p_instance, DisplayServerEnums::WindowID = DisplayServerEnums::MAIN_WINDOW_ID) override { attached = p_instance; }
    ObjectID window_get_attached_instance_id(DisplayServerEnums::WindowID = DisplayServerEnums::MAIN_WINDOW_ID) const override { return attached; }
    void window_set_rect_changed_callback(const Callable &p_callback, DisplayServerEnums::WindowID = DisplayServerEnums::MAIN_WINDOW_ID) override { rect_callback = p_callback; }
    void window_set_window_event_callback(const Callable &p_callback, DisplayServerEnums::WindowID = DisplayServerEnums::MAIN_WINDOW_ID) override { event_callback = p_callback; }
    int window_get_current_screen(DisplayServerEnums::WindowID = DisplayServerEnums::MAIN_WINDOW_ID) const override { return 0; }
    Size2i window_get_size(DisplayServerEnums::WindowID = DisplayServerEnums::MAIN_WINDOW_ID) const override { return extent; }
    Size2i window_get_size_with_decorations(DisplayServerEnums::WindowID = DisplayServerEnums::MAIN_WINDOW_ID) const override { return extent; }
    DisplayServerEnums::WindowMode window_get_mode(DisplayServerEnums::WindowID = DisplayServerEnums::MAIN_WINDOW_ID) const override { return DisplayServerEnums::WINDOW_MODE_FULLSCREEN; }
    bool window_get_flag(DisplayServerEnums::WindowFlags p_flag, DisplayServerEnums::WindowID = DisplayServerEnums::MAIN_WINDOW_ID) const override { return p_flag == DisplayServerEnums::WINDOW_FLAG_BORDERLESS; }
    void window_set_vsync_mode(DisplayServerEnums::VSyncMode, DisplayServerEnums::WindowID = DisplayServerEnums::MAIN_WINDOW_ID) override;
    DisplayServerEnums::VSyncMode window_get_vsync_mode(DisplayServerEnums::WindowID = DisplayServerEnums::MAIN_WINDOW_ID) const override;
    bool window_is_focused(DisplayServerEnums::WindowID = DisplayServerEnums::MAIN_WINDOW_ID) const override;
    bool window_can_draw(DisplayServerEnums::WindowID = DisplayServerEnums::MAIN_WINDOW_ID) const override;
    bool can_any_window_draw() const override { return window_can_draw(); }
    int64_t window_get_native_handle(DisplayServerEnums::HandleType, DisplayServerEnums::WindowID = DisplayServerEnums::MAIN_WINDOW_ID) const override;
};
