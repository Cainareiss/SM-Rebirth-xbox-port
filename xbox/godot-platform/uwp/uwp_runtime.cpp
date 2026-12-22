#include "uwp_runtime.h"
#include <windows.h>
#include <roapi.h>
#include <winstring.h>
#include <windows.applicationmodel.core.h>
#include <windows.applicationmodel.h>
#include <windows.storage.h>
#include <windows.ui.core.h>
#include <windows.gaming.input.h>
#include <wrl/client.h>
#include <algorithm>
#include <atomic>
#include <cwchar>
#include <type_traits>
#include <vector>

using Microsoft::WRL::ComPtr;
namespace AC = ABI::Windows::ApplicationModel::Core;
namespace AM = ABI::Windows::ApplicationModel;
namespace UC = ABI::Windows::UI::Core;
namespace WF = ABI::Windows::Foundation;
namespace GI = ABI::Windows::Gaming::Input;
namespace WS = ABI::Windows::Storage;

namespace {
// The first two methods of Windows.System.IMemoryManagerStatics. Kept local
// because this SDK's generated windows.system.h does not declare the interface.
struct MemoryManagerStatics : IInspectable {
    virtual HRESULT STDMETHODCALLTYPE get_AppMemoryUsage(UINT64 *) = 0;
    virtual HRESULT STDMETHODCALLTYPE get_AppMemoryUsageLimit(UINT64 *) = 0;
};
ComPtr<MemoryManagerStatics> memory_manager;
template <class I> class ComObject : public I {
    std::atomic<ULONG> refs{1};
public:
    HRESULT STDMETHODCALLTYPE QueryInterface(REFIID id, void **out) override {
        if (!out) return E_POINTER;
        *out = nullptr;
        if (id == __uuidof(I) || id == __uuidof(IUnknown) ||
            (std::is_base_of<IInspectable, I>::value && id == __uuidof(IInspectable))) {
            *out = static_cast<I *>(this);
            AddRef();
            return S_OK;
        }
        return E_NOINTERFACE;
    }
    ULONG STDMETHODCALLTYPE AddRef() override { return ++refs; }
    ULONG STDMETHODCALLTYPE Release() override {
        ULONG value = --refs;
        if (!value) delete this;
        return value;
    }
    virtual ~ComObject() = default;
};
template <class I> class InspectableObject : public ComObject<I> {
public:
    HRESULT STDMETHODCALLTYPE GetIids(ULONG *count, IID **ids) override {
        if (!count || !ids) return E_POINTER;
        *count = 0; *ids = nullptr;
        return S_OK;
    }
    HRESULT STDMETHODCALLTYPE GetRuntimeClassName(HSTRING *name) override {
        if (!name) return E_POINTER;
        *name = nullptr; return S_OK;
    }
    HRESULT STDMETHODCALLTYPE GetTrustLevel(TrustLevel *level) override {
        if (!level) return E_POINTER;
        *level = BaseTrust; return S_OK;
    }
};

template <class I> HRESULT factory(const wchar_t *name, ComPtr<I> &out) {
    HSTRING text = nullptr;
    HRESULT hr = WindowsCreateString(name, static_cast<UINT32>(wcslen(name)), &text);
    if (SUCCEEDED(hr)) hr = RoGetActivationFactory(text, __uuidof(I), reinterpret_cast<void **>(out.ReleaseAndGetAddressOf()));
    if (text) WindowsDeleteString(text);
    return hr;
}

ComPtr<UC::ICoreWindow> core_window;
ComPtr<UC::ICoreDispatcher> dispatcher;
ComPtr<GI::IGamepadStatics> pads;
ComPtr<GI::IRawGameControllerStatics> raw_pads;
ComPtr<GI::IGamepad> active_pad;
ComPtr<GI::IRawGameController> active_raw_pad;
std::wstring package_path, data_path;
bool is_closed = false, is_suspended = false;
int (*engine_main)() = nullptr;
int engine_result = 0;
void (*suspend_callback)(bool) = nullptr;

HRESULT folder_path(WS::IStorageFolder *folder, std::wstring &out) {
    ComPtr<WS::IStorageItem> item;
    HRESULT hr = folder->QueryInterface(IID_PPV_ARGS(item.GetAddressOf()));
    HSTRING path = nullptr;
    if (SUCCEEDED(hr)) hr = item->get_Path(&path);
    if (SUCCEEDED(hr)) {
        UINT32 length = 0;
        const wchar_t *value = WindowsGetStringRawBuffer(path, &length);
        out.assign(value, length);
    }
    if (path) WindowsDeleteString(path);
    return hr;
}

HRESULT resolve_paths() {
    ComPtr<AM::IPackageStatics> ps;
    ComPtr<AM::IPackage> package;
    ComPtr<WS::IStorageFolder> folder;
    HRESULT hr = factory(L"Windows.ApplicationModel.Package", ps);
    if (SUCCEEDED(hr)) hr = ps->get_Current(package.GetAddressOf());
    if (SUCCEEDED(hr)) hr = package->get_InstalledLocation(folder.GetAddressOf());
    if (SUCCEEDED(hr)) hr = folder_path(folder.Get(), package_path);
    if (FAILED(hr)) return hr;
    ComPtr<WS::IApplicationDataStatics> ds;
    ComPtr<WS::IApplicationData> data;
    hr = factory(L"Windows.Storage.ApplicationData", ds);
    if (SUCCEEDED(hr)) hr = ds->get_Current(data.GetAddressOf());
    if (SUCCEEDED(hr)) hr = data->get_LocalFolder(folder.ReleaseAndGetAddressOf());
    if (SUCCEEDED(hr)) hr = folder_path(folder.Get(), data_path);
    return hr;
}

class Activated final : public ComObject<WF::ITypedEventHandler<AC::CoreApplicationView *, AM::Activation::IActivatedEventArgs *>> {
    HRESULT STDMETHODCALLTYPE Invoke(AC::ICoreApplicationView *, AM::Activation::IActivatedEventArgs *) override {
        return core_window ? core_window->Activate() : S_OK;
    }
};
class Closed final : public ComObject<WF::ITypedEventHandler<UC::CoreWindow *, UC::CoreWindowEventArgs *>> {
    HRESULT STDMETHODCALLTYPE Invoke(UC::ICoreWindow *, UC::ICoreWindowEventArgs *) override {
        is_closed = true; return S_OK;
    }
};
class KeyDown final : public ComObject<WF::ITypedEventHandler<UC::CoreWindow *, UC::KeyEventArgs *>> {
    HRESULT STDMETHODCALLTYPE Invoke(UC::ICoreWindow *, UC::IKeyEventArgs *args) override {
        ABI::Windows::System::VirtualKey key{};
        if (SUCCEEDED(args->get_VirtualKey(&key)) && (static_cast<unsigned>(key) == 196 || static_cast<unsigned>(key) == 166)) {
            ComPtr<UC::ICoreWindowEventArgs> event;
            if (SUCCEEDED(args->QueryInterface(IID_PPV_ARGS(event.GetAddressOf())))) event->put_Handled(true);
        }
        return S_OK;
    }
};
class Suspending final : public ComObject<WF::IEventHandler<AM::SuspendingEventArgs *>> {
    HRESULT STDMETHODCALLTYPE Invoke(IInspectable *, AM::ISuspendingEventArgs *) override {
        is_suspended = true;
        if (suspend_callback) suspend_callback(true);
        return S_OK;
    }
};
class Resuming final : public ComObject<WF::IEventHandler<IInspectable *>> {
    HRESULT STDMETHODCALLTYPE Invoke(IInspectable *, IInspectable *) override {
        is_suspended = false;
        if (suspend_callback) suspend_callback(false);
        return S_OK;
    }
};

class View final : public InspectableObject<AC::IFrameworkView> {
    ComPtr<AC::ICoreApplicationView> app_view;
    EventRegistrationToken activated{}, closed{}, key{};
    bool has_activated = false, has_closed = false, has_key = false;
public:
    HRESULT STDMETHODCALLTYPE Initialize(AC::ICoreApplicationView *view) override {
        app_view = view;
        ComPtr<Activated> handler; handler.Attach(new Activated);
        HRESULT hr = view->add_Activated(handler.Get(), &activated);
        has_activated = SUCCEEDED(hr);
        return hr;
    }
    HRESULT STDMETHODCALLTYPE SetWindow(UC::ICoreWindow *window) override {
        core_window = window;
        HRESULT hr = window->get_Dispatcher(dispatcher.ReleaseAndGetAddressOf());
        if (FAILED(hr)) return hr;
        ComPtr<Closed> close_handler; close_handler.Attach(new Closed);
        hr = window->add_Closed(close_handler.Get(), &closed);
        if (FAILED(hr)) return hr;
        has_closed = true;
        ComPtr<KeyDown> key_handler; key_handler.Attach(new KeyDown);
        hr = window->add_KeyDown(key_handler.Get(), &key);
        has_key = SUCCEEDED(hr);
        return hr;
    }
    HRESULT STDMETHODCALLTYPE Load(HSTRING) override { return S_OK; }
    HRESULT STDMETHODCALLTYPE Run() override {
        HRESULT hr = resolve_paths();
        if (FAILED(hr)) return hr;
        factory(L"Windows.Gaming.Input.Gamepad", pads);
        factory(L"Windows.Gaming.Input.RawGameController", raw_pads);
        const GUID memory_iid = {0x5c6c279c, 0xd7ca, 0x4779, {0x91, 0x88, 0x40, 0x57, 0x21, 0x9c, 0xe6, 0x4c}};
        HSTRING memory_name = nullptr;
        const wchar_t *memory_class = L"Windows.System.MemoryManager";
        if (SUCCEEDED(WindowsCreateString(memory_class, static_cast<UINT32>(wcslen(memory_class)), &memory_name))) {
            RoGetActivationFactory(memory_name, memory_iid, reinterpret_cast<void **>(memory_manager.ReleaseAndGetAddressOf()));
            WindowsDeleteString(memory_name);
        }
        engine_result = engine_main();
        return S_OK;
    }
    HRESULT STDMETHODCALLTYPE Uninitialize() override {
        if (core_window && has_closed) core_window->remove_Closed(closed);
        if (core_window && has_key) core_window->remove_KeyDown(key);
        if (app_view && has_activated) app_view->remove_Activated(activated);
        has_closed = has_key = has_activated = false;
        memory_manager.Reset(); active_raw_pad.Reset(); active_pad.Reset(); raw_pads.Reset(); pads.Reset(); dispatcher.Reset(); core_window.Reset(); app_view.Reset();
        return S_OK;
    }
};
class ViewSource final : public InspectableObject<AC::IFrameworkViewSource> {
    HRESULT STDMETHODCALLTYPE CreateView(AC::IFrameworkView **view) override {
        if (!view) return E_POINTER;
        *view = new View;
        return S_OK;
    }
};
}

namespace UWP {
int run(int (*p_main)()) {
    HRESULT hr = RoInitialize(RO_INIT_MULTITHREADED);
    if (FAILED(hr)) return static_cast<int>(hr);
    engine_main = p_main;
    {
        ComPtr<AC::ICoreApplication> app;
        hr = factory(L"Windows.ApplicationModel.Core.CoreApplication", app);
        if (SUCCEEDED(hr)) {
            ComPtr<Suspending> suspend; suspend.Attach(new Suspending);
            ComPtr<Resuming> resume; resume.Attach(new Resuming);
            EventRegistrationToken st{}, rt{};
            bool hs = SUCCEEDED(app->add_Suspending(suspend.Get(), &st));
            bool hr_event = SUCCEEDED(app->add_Resuming(resume.Get(), &rt));
            if (hs && hr_event) {
                ComPtr<ViewSource> source; source.Attach(new ViewSource);
                hr = app->Run(source.Get());
            } else hr = E_FAIL;
            if (hs) app->remove_Suspending(st);
            if (hr_event) app->remove_Resuming(rt);
        }
    }
    RoUninitialize();
    return FAILED(hr) ? static_cast<int>(hr) : engine_result;
}
void pump() {
    if (dispatcher && FAILED(dispatcher->ProcessEvents(UC::CoreProcessEventsOption_ProcessAllIfPresent))) is_closed = true;
}
bool closed() { return is_closed; }
bool suspended() { return is_suspended; }
bool visible() {
    boolean value = false;
    return core_window && SUCCEEDED(core_window->get_Visible(&value)) && value;
}
void set_suspend_callback(void (*p_callback)(bool)) { suspend_callback = p_callback; }
IUnknown *window() { return core_window.Get(); }
void size(int &width, int &height) {
    WF::Rect bounds{};
    if (core_window && SUCCEEDED(core_window->get_Bounds(&bounds))) {
        width = static_cast<int>(bounds.Width); height = static_cast<int>(bounds.Height);
    } else width = height = 0;
}
const std::wstring &installed_path() { return package_path; }
const std::wstring &local_path() { return data_path; }
bool read_pad(Pad &out) {
    out = Pad{};
    ComPtr<WF::Collections::IVectorView<GI::Gamepad *>> list;
    UINT32 count = 0;
    ComPtr<GI::IGamepad> first_pad;
    GI::GamepadReading first_reading{};
    if (pads && SUCCEEDED(pads->get_Gamepads(list.GetAddressOf())) &&
        SUCCEEDED(list->get_Size(&count))) {
        out.gamepad_count = static_cast<uint16_t>(std::min<UINT32>(count, UINT16_MAX));
        for (UINT32 index = 0; index < count; ++index) {
            ComPtr<GI::IGamepad> candidate;
            GI::GamepadReading reading{};
            if (FAILED(list->GetAt(index, candidate.GetAddressOf())) ||
                FAILED(candidate->GetCurrentReading(&reading))) continue;
            if (!first_pad) { first_pad = candidate; first_reading = reading; }

            ComPtr<GI::IGameController> game_controller;
            ComPtr<GI::IRawGameController> raw;
            if (raw_pads && SUCCEEDED(candidate.As(&game_controller)) &&
                SUCCEEDED(raw_pads->FromGameController(game_controller.Get(), raw.GetAddressOf()))) {
                UINT16 vendor = 0, product = 0;
                if (SUCCEEDED(raw->get_HardwareVendorId(&vendor)) &&
                    SUCCEEDED(raw->get_HardwareProductId(&product)) && vendor == 0x054c &&
                    (product == 0x0ce6 || product == 0x0df2)) {
                    // Continue to the RawGameController path below. GamepadReading
                    // may expose the DualSense D-pad but omit or mislabel face buttons.
                }
            }
        }
    }

    // DualSense can appear as a raw controller when Windows has no standard
    // Gamepad mapping for it. Prefer its labelled controls and HID axes here.
    if (raw_pads) {
        ComPtr<WF::Collections::IVectorView<GI::RawGameController *>> raw_list;
        UINT32 raw_count = 0;
        if (SUCCEEDED(raw_pads->get_RawGameControllers(raw_list.GetAddressOf())) &&
            SUCCEEDED(raw_list->get_Size(&raw_count))) {
            out.raw_controller_count = static_cast<uint16_t>(std::min<UINT32>(raw_count, UINT16_MAX));
            for (UINT32 index = 0; index < raw_count; ++index) {
                ComPtr<GI::IRawGameController> raw;
                UINT16 vendor = 0, product = 0;
                if (FAILED(raw_list->GetAt(index, raw.GetAddressOf())) ||
                    FAILED(raw->get_HardwareVendorId(&vendor)) ||
                    FAILED(raw->get_HardwareProductId(&product))) continue;
                if (index == 0) {
                    out.first_raw_vendor_id = vendor;
                    out.first_raw_product_id = product;
                }
                if (vendor != 0x054c ||
                    (product != 0x0ce6 && product != 0x0df2)) continue;

                INT32 buttons = 0, switches = 0, axes = 0;
                if (FAILED(raw->get_ButtonCount(&buttons)) || FAILED(raw->get_SwitchCount(&switches)) ||
                    FAILED(raw->get_AxisCount(&axes)) || buttons < 0 || buttons > 128 ||
                    switches < 0 || switches > 16 || axes < 4 || axes > 32) continue;

                std::vector<boolean> button_reading(static_cast<size_t>(buttons));
                std::vector<GI::GameControllerSwitchPosition> switch_reading(static_cast<size_t>(switches));
                std::vector<double> axis_reading(static_cast<size_t>(axes));
                UINT64 timestamp = 0;
                if (FAILED(raw->GetCurrentReading(static_cast<UINT32>(buttons), button_reading.data(),
                    static_cast<UINT32>(switches), switch_reading.data(), static_cast<UINT32>(axes),
                    axis_reading.data(), &timestamp))) continue;

                const uint16_t gamepad_count = out.gamepad_count;
                const uint16_t raw_controller_count = out.raw_controller_count;
                const uint16_t first_raw_vendor_id = out.first_raw_vendor_id;
                const uint16_t first_raw_product_id = out.first_raw_product_id;
                out = Pad{};
                out.gamepad_count = gamepad_count;
                out.raw_controller_count = raw_controller_count;
                out.first_raw_vendor_id = first_raw_vendor_id;
                out.first_raw_product_id = first_raw_product_id;
                out.identity = reinterpret_cast<uintptr_t>(raw.Get());
                out.playstation = true;
                out.raw_controller = true;
                out.vendor_id = vendor; out.product_id = product;
                out.button_count = static_cast<uint16_t>(buttons);
                out.switch_count = static_cast<uint16_t>(switches);
                out.axis_count = static_cast<uint16_t>(axes);
                for (INT32 button = 0; button < buttons; ++button) {
                    GI::GameControllerButtonLabel label = GI::GameControllerButtonLabel_None;
                    const HRESULT label_result = raw->GetButtonLabel(button, &label);
                    if (button < 32) {
                        out.raw_button_labels[button] = SUCCEEDED(label_result) ?
                                static_cast<uint16_t>(label) : UINT16_MAX;
                    }
                    if (FAILED(label_result)) label = GI::GameControllerButtonLabel_None;
                    if (!button_reading[button]) continue;
                    if (button < 32) out.raw_button_mask |= 1u << button;
                    switch (label) {
                        case GI::GameControllerButtonLabel_XboxA:
                        case GI::GameControllerButtonLabel_Cross: out.buttons |= GI::GamepadButtons_A; break;
                        case GI::GameControllerButtonLabel_XboxB:
                        case GI::GameControllerButtonLabel_Circle: out.buttons |= GI::GamepadButtons_B; break;
                        case GI::GameControllerButtonLabel_XboxX:
                        case GI::GameControllerButtonLabel_Square: out.buttons |= GI::GamepadButtons_X; break;
                        case GI::GameControllerButtonLabel_XboxY:
                        case GI::GameControllerButtonLabel_Triangle: out.buttons |= GI::GamepadButtons_Y; break;
                        case GI::GameControllerButtonLabel_XboxMenu:
                        case GI::GameControllerButtonLabel_XboxStart:
                        case GI::GameControllerButtonLabel_Menu:
                        case GI::GameControllerButtonLabel_Start:
                        case GI::GameControllerButtonLabel_Options:
                        case GI::GameControllerButtonLabel_Plus: out.buttons |= GI::GamepadButtons_Menu; break;
                        case GI::GameControllerButtonLabel_XboxView:
                        case GI::GameControllerButtonLabel_XboxBack:
                        case GI::GameControllerButtonLabel_View:
                        case GI::GameControllerButtonLabel_Back:
                        case GI::GameControllerButtonLabel_Share:
                        case GI::GameControllerButtonLabel_Select:
                        case GI::GameControllerButtonLabel_Minus: out.buttons |= GI::GamepadButtons_View; break;
                        case GI::GameControllerButtonLabel_XboxUp:
                        case GI::GameControllerButtonLabel_Up: out.buttons |= GI::GamepadButtons_DPadUp; break;
                        case GI::GameControllerButtonLabel_XboxDown:
                        case GI::GameControllerButtonLabel_Down: out.buttons |= GI::GamepadButtons_DPadDown; break;
                        case GI::GameControllerButtonLabel_XboxLeft:
                        case GI::GameControllerButtonLabel_Left: out.buttons |= GI::GamepadButtons_DPadLeft; break;
                        case GI::GameControllerButtonLabel_XboxRight:
                        case GI::GameControllerButtonLabel_Right: out.buttons |= GI::GamepadButtons_DPadRight; break;
                        case GI::GameControllerButtonLabel_XboxLeftBumper:
                        case GI::GameControllerButtonLabel_LeftBumper:
                        case GI::GameControllerButtonLabel_Left1: out.buttons |= GI::GamepadButtons_LeftShoulder; break;
                        case GI::GameControllerButtonLabel_XboxRightBumper:
                        case GI::GameControllerButtonLabel_RightBumper:
                        case GI::GameControllerButtonLabel_Right1: out.buttons |= GI::GamepadButtons_RightShoulder; break;
                        case GI::GameControllerButtonLabel_XboxLeftTrigger:
                        case GI::GameControllerButtonLabel_LeftTrigger:
                        case GI::GameControllerButtonLabel_Left2: out.lt = 1.0; break;
                        case GI::GameControllerButtonLabel_XboxRightTrigger:
                        case GI::GameControllerButtonLabel_RightTrigger:
                        case GI::GameControllerButtonLabel_Right2: out.rt = 1.0; break;
                        case GI::GameControllerButtonLabel_XboxLeftStickButton:
                        case GI::GameControllerButtonLabel_LeftStickButton:
                        case GI::GameControllerButtonLabel_Left3: out.buttons |= GI::GamepadButtons_LeftThumbstick; break;
                        case GI::GameControllerButtonLabel_XboxRightStickButton:
                        case GI::GameControllerButtonLabel_RightStickButton:
                        case GI::GameControllerButtonLabel_Right3: out.buttons |= GI::GamepadButtons_RightThumbstick; break;
                        default:
                            // GetButtonLabel can return None for unlabelled HID buttons. The
                            // Sony 054C:0CE6/0DF2 has a stable first 12-button prefix;
                            // RawGameController may expose 14 buttons; D-pad is a switch.
                            if (buttons >= 12 && button < 12) {
                                out.raw_button_index_fallback = true;
                                switch (button) {
                                    case 0: out.buttons |= GI::GamepadButtons_X; break; // Square
                                    case 1: out.buttons |= GI::GamepadButtons_A; break; // Cross
                                    case 2: out.buttons |= GI::GamepadButtons_B; break; // Circle
                                    case 3: out.buttons |= GI::GamepadButtons_Y; break; // Triangle
                                    case 4: out.buttons |= GI::GamepadButtons_LeftShoulder; break; // L1
                                    case 5: out.buttons |= GI::GamepadButtons_RightShoulder; break; // R1
                                    case 6: out.lt = 1.0; break; // L2 digital button
                                    case 7: out.rt = 1.0; break; // R2 digital button
                                    case 8: out.buttons |= GI::GamepadButtons_View; break; // Create
                                    case 9: out.buttons |= GI::GamepadButtons_Menu; break; // Options
                                    case 10: out.buttons |= GI::GamepadButtons_LeftThumbstick; break; // L3
                                    case 11: out.buttons |= GI::GamepadButtons_RightThumbstick; break; // R3
                                }
                            }
                            break;
                    }
                }
                for (const auto position : switch_reading) {
                    switch (position) {
                        case GI::GameControllerSwitchPosition_Up: out.buttons |= GI::GamepadButtons_DPadUp; break;
                        case GI::GameControllerSwitchPosition_UpRight: out.buttons |= GI::GamepadButtons_DPadUp | GI::GamepadButtons_DPadRight; break;
                        case GI::GameControllerSwitchPosition_Right: out.buttons |= GI::GamepadButtons_DPadRight; break;
                        case GI::GameControllerSwitchPosition_DownRight: out.buttons |= GI::GamepadButtons_DPadDown | GI::GamepadButtons_DPadRight; break;
                        case GI::GameControllerSwitchPosition_Down: out.buttons |= GI::GamepadButtons_DPadDown; break;
                        case GI::GameControllerSwitchPosition_DownLeft: out.buttons |= GI::GamepadButtons_DPadDown | GI::GamepadButtons_DPadLeft; break;
                        case GI::GameControllerSwitchPosition_Left: out.buttons |= GI::GamepadButtons_DPadLeft; break;
                        case GI::GameControllerSwitchPosition_UpLeft: out.buttons |= GI::GamepadButtons_DPadUp | GI::GamepadButtons_DPadLeft; break;
                        default: break;
                    }
                }
                auto centered = [](double value) { return (std::clamp(value, 0.0, 1.0) - 0.5) * 2.0; };
                out.lx = centered(axis_reading[0]); out.ly = -centered(axis_reading[1]);
                out.rx = centered(axis_reading[2]); out.ry = -centered(axis_reading[3]);
                if (axes > 4) out.lt = std::max(out.lt, std::clamp(axis_reading[4], 0.0, 1.0));
                if (axes > 5) out.rt = std::max(out.rt, std::clamp(axis_reading[5], 0.0, 1.0));
                active_pad.Reset(); active_raw_pad = raw;
                return true;
            }
        }
    }

    if (first_pad) {
        active_pad = first_pad; active_raw_pad.Reset();
        out.identity = reinterpret_cast<uintptr_t>(first_pad.Get());
        out.buttons = static_cast<uint32_t>(first_reading.Buttons);
        out.raw_button_mask = out.buttons;
        out.lt = first_reading.LeftTrigger; out.rt = first_reading.RightTrigger;
        out.lx = first_reading.LeftThumbstickX; out.ly = first_reading.LeftThumbstickY;
        out.rx = first_reading.RightThumbstickX; out.ry = first_reading.RightThumbstickY;
        return true;
    }

    active_pad.Reset(); active_raw_pad.Reset();
    return false;
}
bool memory_budget(uint64_t &used, uint64_t &limit) {
    used = limit = 0;
    return memory_manager && SUCCEEDED(memory_manager->get_AppMemoryUsage(&used)) &&
        SUCCEEDED(memory_manager->get_AppMemoryUsageLimit(&limit)) && limit > 0;
}
}
