"""Compiles Luau and the game's bridge to it (#4973).

    python build.py windows|linux|android <output folder>

Writes a static library, which a game compiled ahead of time links in, and for Windows and Linux a shared one beside it,
which the editor's builds load. Windows needs Visual Studio's C++ tools, linux clang++, and android the NDK's, named by
ANDROID_NDK_ROOT. Every target computes in the same way: no fused multiplications, which would round otherwise."""
import os
import pathlib
import re
import subprocess
import sys
import traceback

HERE = pathlib.Path(__file__).resolve().parent
PARTS = ["Common", "Ast", "Bytecode", "Compiler", "VM"]
NAME = "rebirth_luau"


def sources() -> list[pathlib.Path]:
    return [HERE / "ModBridge.cpp", *(file for part in PARTS for file in sorted((HERE / "luau" / part / "src").glob("*.cpp")))]


def includes() -> list[str]:
    return [str(HERE / "luau" / part / "include") for part in PARTS]


def windows(out: pathlib.Path) -> None:
    vswhere = pathlib.Path(os.environ["ProgramFiles(x86)"]) / "Microsoft Visual Studio/Installer/vswhere.exe"
    found = subprocess.run(
        [vswhere, "-latest", "-products", "*", "-requires", "Microsoft.VisualStudio.Component.VC.Tools.x86.x64", "-property", "installationPath"],
        check=True, capture_output=True, text=True).stdout.strip()
    if not found:
        raise RuntimeError("No Visual Studio with the C++ tools was found.")
    options = out / "compile.rsp"
    options.write_text("\n".join(
        ["/nologo /c /MP /O2 /EHsc /MT /DNDEBUG /std:c++17 /W0 /fp:precise", f'/Fo"{out.as_posix()}/"',
         *(f'/I"{each}"' for each in includes()), *(f'"{each}"' for each in sources())]), encoding="utf-8")
    objects = out / "link.rsp"
    objects.write_text("\n".join(f'"{out / (each.stem + ".obj")}"' for each in sources()), encoding="utf-8")
    script = out / "build.cmd"
    script.write_text("\r\n".join([
        "@echo off", f'call "{found}\\VC\\Auxiliary\\Build\\vcvars64.bat" >nul || exit /b 1',
        f'cl @"{options}" || exit /b 1', f'lib /nologo /out:"{out / (NAME + ".lib")}" @"{objects}" || exit /b 1',
        f'link /nologo /dll /out:"{out / (NAME + ".dll")}" /implib:"{out / "shared.lib"}" @"{objects}" || exit /b 1']), encoding="utf-8")
    subprocess.run(["cmd", "/c", str(script)], check=True)


def seal(out: pathlib.Path, compiler: list[str], copier: str, objects: list[str]) -> str:
    """One object of them all and the C++ library they use, only the bridge's own functions seen from outside. .NET's
    runtime for Android holds an unwinder of its own under the same names (__unw_step), and a C++ exception raised with
    the two mixed is never caught."""
    whole, sealed = out / "whole.o", out / "sealed.o"
    subprocess.run(
        [*compiler, "-nostdlib", "-r", *objects, "-Wl,--start-group", "-lc++_static", "-lc++abi", "-lunwind", "-Wl,--end-group", "-o", str(whole)],
        check=True)
    names = re.findall(r"^BRIDGE .*?(Mod[A-Z]\w*)\(", (HERE / "ModBridge.cpp").read_text(encoding="utf-8"), re.MULTILINE)
    subprocess.run([copier, *(f"--keep-global-symbol={name}" for name in names), str(whole), str(sealed)], check=True)
    return str(sealed)


def clang(out: pathlib.Path, compiler: list[str], archiver: str, shared: bool, copier: str | None = None) -> None:
    objects = []
    for source in sources():
        made = out / (source.stem + ".o")
        subprocess.run(
            [*compiler, "-c", "-O2", "-DNDEBUG", "-std=c++17", "-fPIC", "-ffp-contract=off", "-fvisibility=hidden",
             *(f"-I{each}" for each in includes()), str(source), "-o", str(made)], check=True)
        objects.append(str(made))
    if copier is not None:
        objects = [seal(out, compiler, copier, objects)]
    library = out / f"lib{NAME}.a"
    library.unlink(missing_ok=True)
    subprocess.run([archiver, "rcs", str(library), *objects], check=True)
    if shared:
        subprocess.run([*compiler, "-shared", *objects, "-o", str(out / f"lib{NAME}.so")], check=True)


def main() -> int:
    if len(sys.argv) != 3 or sys.argv[1] not in ("windows", "linux", "android"):
        sys.stderr.write(__doc__ + "\n")
        return 2
    out = pathlib.Path(sys.argv[2]).resolve()
    out.mkdir(parents=True, exist_ok=True)
    if sys.argv[1] == "windows":
        windows(out)
    elif sys.argv[1] == "linux":
        clang(out, ["clang++"], "llvm-ar", shared=True)
    else:
        host = "windows-x86_64" if os.name == "nt" else "linux-x86_64"
        tools = pathlib.Path(os.environ["ANDROID_NDK_ROOT"]) / "toolchains/llvm/prebuilt" / host / "bin"
        suffix = ".exe" if os.name == "nt" else ""
        # The level .NET's own linux-bionic build links for.
        clang(out, [str(tools / f"clang++{suffix}"), "--target=aarch64-linux-android21"], str(tools / f"llvm-ar{suffix}"), shared=False,
              copier=str(tools / f"llvm-objcopy{suffix}"))
    return 0


if __name__ == "__main__":
    try:
        sys.exit(main())
    except Exception:
        traceback.print_exc()
        sys.exit(1)
