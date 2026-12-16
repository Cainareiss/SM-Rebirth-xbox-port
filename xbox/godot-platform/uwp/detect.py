"""Experimental Xbox UWP target. Desktop dependencies must not leak into it."""
import importlib.util
import os
from pathlib import Path

_spec = importlib.util.spec_from_file_location("godot_windows_detect", Path(__file__).parents[1] / "windows/detect.py")
_windows = importlib.util.module_from_spec(_spec)
_spec.loader.exec_module(_windows)


def get_name():
    return "Xbox UWP (experimental)"


def can_build():
    return _windows.can_build()


def get_opts():
    options = _windows.get_opts()
    for i, option in enumerate(options):
        if isinstance(option, tuple) and option[0] == "mesa_libs":
            options[i] = (option[0], option[1], str(Path(__file__).resolve().parents[2] / "bin/build_deps/mesa"))
    return options


def get_tools(env):
    return _windows.get_tools(env)


def get_flags():
    return {"arch": "x86_64", "d3d12": True, "vulkan": False,
            "opengl3": False, "sdl": False, "accesskit": False, "xaudio2": True,
            "supported": ["d3d12", "xaudio2", "mono"]}


def configure(env):
    if env["arch"] != "x86_64" or env["target"] == "editor":
        raise ValueError("UWP currently targets Xbox x64 export templates only")
    for key in ("vulkan", "opengl3", "angle", "winrt", "accesskit", "sdl", "use_pix"):
        env[key] = False
    env["d3d12"] = True
    env["agility_sdk_path"] = ""
    env["mesa_libs"] = os.path.abspath(env["mesa_libs"])
    _windows.configure(env)
    env["CPPDEFINES"] = [d for d in env["CPPDEFINES"] if d not in ("WASAPI_ENABLED", "WINMIDI_ENABLED")]
    env.Prepend(CPPPATH=["#platform/uwp"])
    env.Append(CPPDEFINES=["UWP_ENABLED", ("WINAPI_FAMILY", "WINAPI_FAMILY_APP")])
    if env.msvc:
        raise ValueError("This checkpoint validates the LLVM-MinGW UWP toolchain only")
    prefix = os.path.join(env["mingw_prefix"], "bin", "x86_64-w64-mingw32uwp-")
    env["CC"], env["CXX"] = prefix + "clang", prefix + "clang++"
    env["LIBS"] = ["windowsapp", "ws2_32", "d3d12", "dxgi", "dxguid", "bcrypt", "xaudio2_9", "libNIR.windows.x86_64"]
    env.Append(LINKFLAGS=["-Wl,--appcontainer"])
