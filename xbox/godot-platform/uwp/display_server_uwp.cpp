#include "display_server_uwp.h"
#include "uwp_runtime.h"
#include "core/input/input.h"
#include "core/string/print_string.h"
#include "core/variant/variant.h"
#include "servers/rendering/renderer_rd/renderer_compositor_rd.h"

Vector<String> DisplayServerUWP::drivers() { return {"d3d12"}; }
void DisplayServerUWP::register_driver() { register_create_function("uwp", create, drivers); }
DisplayServer *DisplayServerUWP::create(const String &driver, DisplayServerEnums::WindowMode, DisplayServerEnums::VSyncMode vsync,
        uint32_t, const Vector2i *, const Vector2i &, int, DisplayServerEnums::Context, int64_t, Error &error) {
    if (driver != "d3d12") { error = ERR_UNAVAILABLE; return nullptr; }
    auto *display = memnew(DisplayServerUWP(vsync, error));
    if (error != OK) { memdelete(display); return nullptr; }
    return display;
}
DisplayServerUWP::DisplayServerUWP(DisplayServerEnums::VSyncMode vsync, Error &error) {
    error = ERR_CANT_CREATE;
    if (!UWP::window()) return;
    UWP::size(extent.x, extent.y);
    if (extent.x <= 0 || extent.y <= 0) extent = Size2i(1920, 1080);
    context = memnew(RenderingContextDriverD3D12);
    error = context->initialize();
    if (error != OK) return;
    RenderingContextDriverD3D12::WindowPlatformData data{UWP::window()};
    error = context->window_create(DisplayServerEnums::MAIN_WINDOW_ID, &data);
    if (error != OK) return;
    has_surface = true;
    context->window_set_size(DisplayServerEnums::MAIN_WINDOW_ID, extent.x, extent.y);
    context->window_set_vsync_mode(DisplayServerEnums::MAIN_WINDOW_ID, vsync);
    device = memnew(RenderingDevice);
    error = device->initialize(context, DisplayServerEnums::MAIN_WINDOW_ID);
    if (error != OK) return;
    error = device->screen_create(DisplayServerEnums::MAIN_WINDOW_ID);
    if (error != OK) return;
    has_screen = true;
    RendererCompositorRD::make_current();
}
DisplayServerUWP::~DisplayServerUWP() {
    if (device) {
        if (has_screen) device->screen_free(DisplayServerEnums::MAIN_WINDOW_ID);
        memdelete(device);
    }
    if (context) {
        if (has_surface) context->window_destroy(DisplayServerEnums::MAIN_WINDOW_ID);
        memdelete(context);
    }
}
void DisplayServerUWP::window_set_vsync_mode(DisplayServerEnums::VSyncMode mode, DisplayServerEnums::WindowID) {
    if (has_surface) context->window_set_vsync_mode(DisplayServerEnums::MAIN_WINDOW_ID, mode);
}
DisplayServerEnums::VSyncMode DisplayServerUWP::window_get_vsync_mode(DisplayServerEnums::WindowID) const {
    return has_surface ? context->window_get_vsync_mode(DisplayServerEnums::MAIN_WINDOW_ID) : DisplayServerEnums::VSYNC_ENABLED;
}
bool DisplayServerUWP::window_is_focused(DisplayServerEnums::WindowID) const { return UWP::visible() && !UWP::suspended(); }
bool DisplayServerUWP::window_can_draw(DisplayServerEnums::WindowID) const { return device && !UWP::closed() && window_is_focused(); }
int64_t DisplayServerUWP::window_get_native_handle(DisplayServerEnums::HandleType type, DisplayServerEnums::WindowID) const {
    return type == DisplayServerEnums::WINDOW_HANDLE ? reinterpret_cast<int64_t>(UWP::window()) : 0;
}
void DisplayServerUWP::poll_pad() {
    static uint16_t previous_gamepad_count = UINT16_MAX;
    static uint16_t previous_raw_count = UINT16_MAX;
    static uint16_t previous_raw_vendor = UINT16_MAX;
    static uint16_t previous_raw_product = UINT16_MAX;
    static bool input_sample_logged = false;
    static uint32_t previous_raw_buttons = UINT32_MAX;
    static uint32_t previous_mapped_buttons = UINT32_MAX;
    UWP::Pad pad;
    bool connected = !UWP::suspended() && UWP::read_pad(pad);
    Input *input = Input::get_singleton();
    if (pad.gamepad_count != previous_gamepad_count) {
        print_line("UWP input: Gamepad count=", pad.gamepad_count);
        previous_gamepad_count = pad.gamepad_count;
    }
    if (pad.raw_controller_count != previous_raw_count || pad.first_raw_vendor_id != previous_raw_vendor ||
            pad.first_raw_product_id != previous_raw_product) {
        print_line("UWP input: RawGameController count=", pad.raw_controller_count,
                " first VID:PID=", pad.first_raw_vendor_id, ":", pad.first_raw_product_id);
        previous_raw_count = pad.raw_controller_count;
        previous_raw_vendor = pad.first_raw_vendor_id;
        previous_raw_product = pad.first_raw_product_id;
    }
    if (pad_identity && (!connected || pad.identity != pad_identity)) {
        print_line("UWP input: controller disconnected");
        input->joy_connection_changed(0, false, "");
        pad_identity = 0;
        input_sample_logged = false;
        previous_raw_buttons = UINT32_MAX;
        previous_mapped_buttons = UINT32_MAX;
    }
    if (!connected) return;
    if (!pad_identity) {
        input->joy_connection_changed(0, true, pad.playstation ? "DualSense Wireless Controller" : "Xbox UWP Gamepad");
        pad_identity = pad.identity;
        print_line("UWP input: controller connected name=", pad.playstation ? "DualSense" : "Gamepad",
                " source=", pad.raw_controller ? "RawGameController" : "Gamepad",
                " VID:PID=", pad.vendor_id, ":", pad.product_id,
                " buttons/switches/axes=", pad.button_count, "/", pad.switch_count, "/", pad.axis_count);
        if (pad.raw_controller) {
            for (uint16_t index = 0; index < pad.button_count && index < 32; ++index) {
                print_line("UWP input: DualSense button index=", index,
                        " label-enum=", pad.raw_button_labels[index]);
            }
        }
        previous_raw_buttons = pad.raw_button_mask;
        previous_mapped_buttons = pad.buttons;
    }
    if (!input_sample_logged && (pad.raw_button_mask != 0 || pad.buttons != 0 ||
            pad.lt > 0.25 || pad.rt > 0.25 || pad.lx > 0.25 || pad.lx < -0.25 ||
            pad.ly > 0.25 || pad.ly < -0.25 || pad.rx > 0.25 || pad.rx < -0.25 ||
            pad.ry > 0.25 || pad.ry < -0.25)) {
        print_line("UWP input: first non-neutral sample raw-buttons=", pad.raw_button_mask,
                " mapped-buttons=", pad.buttons, " axes L=", pad.lx, ",", pad.ly,
                " R=", pad.rx, ",", pad.ry, " triggers=", pad.lt, ",", pad.rt);
        input_sample_logged = true;
    }
    if (pad.raw_button_mask != previous_raw_buttons || pad.buttons != previous_mapped_buttons) {
        print_line("UWP input: button state raw-mask=", pad.raw_button_mask,
                " mapped-mask=", pad.buttons,
                " sony-index-fallback=", pad.raw_button_index_fallback);
        previous_raw_buttons = pad.raw_button_mask;
        previous_mapped_buttons = pad.buttons;
    }
    static const JoyButton buttons[] = {JoyButton::START, JoyButton::BACK, JoyButton::A, JoyButton::B,
        JoyButton::X, JoyButton::Y, JoyButton::DPAD_UP, JoyButton::DPAD_DOWN, JoyButton::DPAD_LEFT,
        JoyButton::DPAD_RIGHT, JoyButton::LEFT_SHOULDER, JoyButton::RIGHT_SHOULDER, JoyButton::LEFT_STICK, JoyButton::RIGHT_STICK};
    for (unsigned i = 0; i < 14; ++i) input->joy_button(0, buttons[i], (pad.buttons & (1u << i)) != 0);
    input->joy_axis(0, JoyAxis::LEFT_X, pad.lx); input->joy_axis(0, JoyAxis::LEFT_Y, -pad.ly);
    input->joy_axis(0, JoyAxis::RIGHT_X, pad.rx); input->joy_axis(0, JoyAxis::RIGHT_Y, -pad.ry);
    input->joy_axis(0, JoyAxis::TRIGGER_LEFT, pad.lt); input->joy_axis(0, JoyAxis::TRIGGER_RIGHT, pad.rt);
}
void DisplayServerUWP::process_events() {
    UWP::pump();
    int width, height; UWP::size(width, height);
    if (width > 0 && height > 0 && extent != Size2i(width, height)) {
        extent = Size2i(width, height);
        if (has_surface) context->window_set_size(DisplayServerEnums::MAIN_WINDOW_ID, width, height);
        if (rect_callback.is_valid()) rect_callback.call(Rect2i(Point2i(), extent));
    }
    bool now_focused = window_is_focused();
    if (focused != now_focused) {
        focused = now_focused;
        if (event_callback.is_valid()) event_callback.call(focused ? DisplayServerEnums::WINDOW_EVENT_FOCUS_IN : DisplayServerEnums::WINDOW_EVENT_FOCUS_OUT);
    }
    if (UWP::closed() && !close_sent) {
        close_sent = true;
        if (event_callback.is_valid()) event_callback.call(DisplayServerEnums::WINDOW_EVENT_CLOSE_REQUEST);
    }
    poll_pad();
    Input::get_singleton()->flush_buffered_events();
    static uint16_t memory_sample_frames = 0;
    if (++memory_sample_frames >= 600) {
        memory_sample_frames = 0;
        uint64_t used = 0, limit = 0;
        if (UWP::memory_budget(used, limit)) {
            print_line("UWP memory: app-bytes=", used, " budget-bytes=", limit);
        }
    }
}
