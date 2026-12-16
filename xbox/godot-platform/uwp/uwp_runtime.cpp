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
#include <atomic>
#include <cwchar>
#include <type_traits>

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
ComPtr<GI::IGamepad> active_pad;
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
        memory_manager.Reset(); active_pad.Reset(); pads.Reset(); dispatcher.Reset(); core_window.Reset(); app_view.Reset();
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
    if (!pads || FAILED(pads->get_Gamepads(list.GetAddressOf())) ||
        FAILED(list->get_Size(&count)) || count == 0) { active_pad.Reset(); return false; }
    ComPtr<GI::IGamepad> pad;
    if (FAILED(list->GetAt(0, pad.GetAddressOf()))) { active_pad.Reset(); return false; }
    GI::GamepadReading reading{};
    if (FAILED(pad->GetCurrentReading(&reading))) { active_pad.Reset(); return false; }
    active_pad = pad;
    out.identity = reinterpret_cast<uintptr_t>(pad.Get());
    out.buttons = static_cast<uint32_t>(reading.Buttons);
    out.lt = reading.LeftTrigger; out.rt = reading.RightTrigger;
    out.lx = reading.LeftThumbstickX; out.ly = reading.LeftThumbstickY;
    out.rx = reading.RightThumbstickX; out.ry = reading.RightThumbstickY;
    return true;
}
bool memory_budget(uint64_t &used, uint64_t &limit) {
    used = limit = 0;
    return memory_manager && SUCCEEDED(memory_manager->get_AppMemoryUsage(&used)) &&
        SUCCEEDED(memory_manager->get_AppMemoryUsageLimit(&limit)) && limit > 0;
}
}
