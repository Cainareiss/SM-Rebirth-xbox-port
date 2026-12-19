#include "os_uwp.h"
#include "uwp_runtime.h"
#include "main/main.h"
#include <cstdio>
#include <cstdlib>
#include <direct.h>
#include <vector>

static int start_engine() {
    std::wstring logfile = UWP::local_path() + L"\\rebirth-boot.log";
    _wfreopen(logfile.c_str(), L"w", stderr);
    setvbuf(stderr, nullptr, _IONBF, 0);
    std::wstring engine_log = UWP::local_path() + L"\\rebirth-engine.log";
    _wfreopen(engine_log.c_str(), L"w", stdout);
    setvbuf(stdout, nullptr, _IONBF, 0);
    fprintf(stderr, "Rebirth Godot UWP / DX12 / experimental engine\n");
    OS_UWP os;
    String installed = String::utf16(reinterpret_cast<const char16_t *>(UWP::installed_path().c_str()));
    os.set_cwd(installed);
    Vector<CharString> arguments;
    // Release templates intentionally reject --path/--main-pack overrides.
    // The CWD and executable path resolve the adjacent packaged .pck instead.
    for (const String &arg : {String("--verbose"), String("--display-driver"), String("uwp"),
            String("--rendering-method"), String("mobile"), String("--rendering-driver"), String("d3d12"),
            String("--"), String("--assets=") + installed.path_join("assets")}) arguments.push_back(arg.utf8());
    std::vector<char *> argv;
    for (int i = 0; i < arguments.size(); ++i) argv.push_back(arguments.write[i].ptrw());
    CharString exe = os.get_executable_path().utf8();
    Error error = Main::setup(exe.get_data(), argv.size(), argv.data());
    if (error != OK) {
        fprintf(stderr, "Main::setup failed: %d\n", error);
        return error == ERR_HELP ? 0 : 1;
    }
    const int start_result = Main::start();
    if (start_result == EXIT_SUCCESS) {
        os.run();
    } else {
        fprintf(stderr, "Main::start failed before entering the UWP loop: %d\n", start_result);
    }
    Main::cleanup();
    return start_result == EXIT_SUCCESS ? os.get_exit_code() : start_result;
}
int main() { return UWP::run(start_engine); }
