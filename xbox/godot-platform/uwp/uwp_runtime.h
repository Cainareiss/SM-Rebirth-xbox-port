#pragma once
#include <cstdint>
#include <string>
struct IUnknown;

namespace UWP {
struct Pad {
    uintptr_t identity = 0;
    uint32_t buttons = 0;
    uint32_t raw_button_mask = 0;
    uint16_t raw_button_labels[32]{};
    double lt = 0, rt = 0, lx = 0, ly = 0, rx = 0, ry = 0;
    uint16_t vendor_id = 0, product_id = 0;
    uint16_t button_count = 0, switch_count = 0, axis_count = 0;
    uint16_t gamepad_count = 0, raw_controller_count = 0;
    uint16_t first_raw_vendor_id = 0, first_raw_product_id = 0;
    bool playstation = false;
    bool raw_controller = false;
    bool raw_button_index_fallback = false;
};
int run(int (*p_main)());
void pump();
bool closed();
bool visible();
bool suspended();
void set_suspend_callback(void (*p_callback)(bool));
IUnknown *window();
void size(int &r_width, int &r_height);
const std::wstring &installed_path();
const std::wstring &local_path();
bool read_pad(Pad &r_pad);
bool memory_budget(uint64_t &r_used, uint64_t &r_limit);
}
