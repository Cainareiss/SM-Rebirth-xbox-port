#pragma once
#include <cstdint>
#include <string>
struct IUnknown;

namespace UWP {
struct Pad {
    uintptr_t identity = 0;
    uint32_t buttons = 0;
    double lt = 0, rt = 0, lx = 0, ly = 0, rx = 0, ry = 0;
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
