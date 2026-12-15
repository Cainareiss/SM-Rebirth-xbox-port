"""ROM-free packaging, GitHub release publication, and receipted Discord announcements."""
import base64
import gzip
import hashlib
import io
import json
import os
from pathlib import Path
import re
import shutil
import subprocess
import sys
import tarfile
import tempfile
import urllib.error
import urllib.parse
import urllib.request
import zipfile

TAG = re.compile(r"v(0|[1-9]\d*)\.(0|[1-9]\d*)\.(0|[1-9]\d*)(?:-([0-9A-Za-z]+(?:[.-][0-9A-Za-z]+)*))?\Z")
RECEIPT = re.compile(r"\n?<!-- discord-release: (\{[^\n]*\}) -->")
GUILD_ID = "1547270817312809112"


def version(tag):
    if not TAG.fullmatch(tag):
        raise ValueError("Release tags must be vMAJOR.MINOR.PATCH, optionally followed by -prerelease.")
    return tag[1:]


def check_names(names):
    for name in names:
        normalized = name.replace("\\", "/").lower()
        parts = normalized.split("/")
        if (any(p in {"..", "logs"} for p in parts)
                or normalized.startswith("/")
                or normalized.endswith((".smc", ".sfc", ".wav", ".ogg", ".srm", ".keystore", ".jks"))):
            raise ValueError(f"Release contains private game data or signing material: {name}")


def check_archive(path):
    if path.name.endswith(".tar.gz"):
        check_tarball(path)
        return
    if path.name.endswith(".AppImage"):
        check_appimage(path)
        return
    with zipfile.ZipFile(path) as archive:
        check_names(archive.namelist())
        if archive.testzip() is not None:
            raise ValueError(f"Corrupt release archive: {path.name}")


# The machines the Linux build is made for, as Godot names them (#4708, #4810).
LINUX_MACHINES = ("x86_64", "arm64")


def linux_programs(machine):
    # The programs of the Linux build, which the player runs: the archive gives them leave to run, and nothing else.
    return (f"SuperMetroidRebirth.{machine}", "SuperMetroidRebirthAssets")


def linux_machine(name):
    # The machine the Linux build in the file `name` is for, which its name ends in.
    for machine in LINUX_MACHINES:
        if f"-linux-{machine}." in name:
            return machine
    raise ValueError(f"The Linux build {name} names no machine it is for: {', '.join(LINUX_MACHINES)}.")


def check_appimage(path):
    # An AppImage is an ELF program, its runtime, marked as an AppImage of the second type, with the packed files after it.
    with open(path, "rb") as image:
        start = image.read(11)
    if start[:4] != b"\x7fELF" or start[8:11] != b"AI\x02":
        raise ValueError(f"{path.name} is not an AppImage.")


def check_tarball(path):
    # A tar keeps what the Linux build needs and a zip loses: which files may be run (#4708).
    programs = linux_programs(linux_machine(path.name))
    with tarfile.open(path, "r:gz") as archive:
        members = archive.getmembers()
        check_names(member.name for member in members)
        for member in members:
            if not (member.isfile() or member.isdir()):
                raise ValueError(f"Release archive holds something other than files and folders: {member.name}")
            runs = member.isfile() and member.name in programs
            if bool(member.mode & 0o111) != (runs or member.isdir()):
                raise ValueError(f"Release archive gives the wrong leave to run: {member.name}")
        for program in programs:
            if program not in {member.name for member in members if member.isfile()}:
                raise ValueError(f"Release archive is missing {program}.")


# The builds a release carries of the game, Rebirth, the Godot game under godot/.
ARTIFACTS = {
    "rebirth-windows": "SuperMetroid-Rebirth-windows-x64.zip",
    "rebirth-linux-x86_64": "SuperMetroid-Rebirth-linux-x86_64.tar.gz",
    "rebirth-linux-arm64": "SuperMetroid-Rebirth-linux-arm64.tar.gz",
    "rebirth-appimage-x86_64": "SuperMetroid-Rebirth-linux-x86_64.AppImage",
    "rebirth-appimage-arm64": "SuperMetroid-Rebirth-linux-arm64.AppImage",
    "rebirth-android": "SuperMetroid-Rebirth-android-arm64.apk",
    "rebirth-android-diagnostic": "SuperMetroid-Rebirth-android-diagnostic.apk",
}
# The compiled game's debug symbols, which no build carries, kept beside the builds as assets of their own to name the
# game's frames in a player's crash report or frame-time diagnostic: per build, the asset's name and how its file
# begins. Gzip-compressed. Android's are an ELF file of debug sections, Engine.so.dbg (#4816); Windows' a PDB,
# Engine.pdb (#4950).
SYMBOLS = {
    "android": ("SuperMetroid-Rebirth-android-arm64-symbols.dbg.gz", b"\x7fELF"),
    "windows": ("SuperMetroid-Rebirth-windows-x64-symbols.pdb.gz", b"Microsoft C/C++ MSF 7.00\r\n\x1aDS\0\0\0"),
}
# Where in an APK Godot packs the files the game's .NET build publishes, which must hold no symbols or documentation.
ANDROID_PUBLISHED = "assets/.godot/mono/publish/"
# recomplauncher.json tells RecompLauncher how to start Rebirth and where its saves are (#4669); the launcher reads it
# only from the top of the release's zip, never from the repository.
REBIRTH_WINDOWS_FILES = ("SuperMetroidRebirth.exe", "SuperMetroidRebirthAssets.exe", "SuperMetroidRebirthDiagnostic.exe",
                         "REBIRTH-SETUP.md", "CREDITS.md",
                         "recomplauncher.json")
# What each of Rebirth's computer builds must carry.
REBIRTH_DESKTOP_FILES = {"rebirth-windows": REBIRTH_WINDOWS_FILES} | {
    f"rebirth-{kind}-{machine}": (*linux_programs(machine), "REBIRTH-SETUP.md", "CREDITS.md")
    for kind in ("linux", "appimage") for machine in LINUX_MACHINES}


# What a desktop build carries if its game runs on .NET's JIT. Every exported game is compiled ahead of time (NativeAOT,
# #4778, #4865): a desktop build with any of these was exported wrongly.
JIT_RUNTIME_FILES = ("coreclr.dll", "hostfxr.dll", "libcoreclr.so", "libhostfxr.so", "System.Private.CoreLib.dll")


def check_compiled_ahead_of_time(files):
    carried = sorted(str(path) for path in files if path.name in JIT_RUNTIME_FILES)
    if carried:
        raise ValueError(f"The build carries a JIT runtime; every exported game is compiled ahead of time: {', '.join(carried)}")


def zip_folder(source, target, files):
    with zipfile.ZipFile(target, "w", zipfile.ZIP_DEFLATED) as archive:
        for path in sorted(files):
            archive.write(path, path.relative_to(source))


def tar_folder(source, target, files):
    # Each file's leave to run is set here, by name, not taken from the disk it was exported to.
    programs = linux_programs(linux_machine(target.name))

    def member(info):
        info.uid = info.gid = 0
        info.uname = info.gname = ""
        info.mode = 0o755 if info.isdir() or info.name in programs else 0o644
        return info

    folders = sorted({parent for path in files for parent in path.relative_to(source).parents if parent != Path(".")})
    with tarfile.open(target, "w:gz") as archive:
        for folder in folders:
            archive.add(source / folder, folder.as_posix(), recursive=False, filter=member)
        for path in sorted(files):
            archive.add(path, path.relative_to(source).as_posix(), recursive=False, filter=member)


# An AppImage's runtime, the program it begins with, which mounts the files packed after it and runs their AppRun: the
# AppImage project's own, a release that does not change, checked against the sums the repository keeps
# (tools/appimage/runtime.sha256). Per machine, as it names them. See docs/releases.md.
APPIMAGE_RUNTIME_REPO = "AppImage/type2-runtime"
APPIMAGE_RUNTIME_RELEASE = "20251108"
APPIMAGE_RUNTIMES = {"x86_64": "runtime-x86_64", "arm64": "runtime-aarch64"}
APPIMAGE_FOLDER = Path(__file__).resolve().parent / "appimage"
APPIMAGE_ICON = Path(__file__).resolve().parent.parent / "godot/game/icon/launcher_192.png"


def appimage_runtime(machine, folder):
    # Downloads the runtime for `machine` into `folder` and checks it against the sum the repository keeps.
    name = APPIMAGE_RUNTIMES[machine]
    gh("release", "download", APPIMAGE_RUNTIME_RELEASE, "--repo", APPIMAGE_RUNTIME_REPO, "--pattern", name, "--dir", str(folder))
    sums = {file: digest for digest, file in (line.split() for line in (APPIMAGE_FOLDER / "runtime.sha256").read_text(encoding="utf-8").splitlines())}
    digest = hashlib.sha256((folder / name).read_bytes()).hexdigest()
    if digest != sums[name]:
        raise ValueError(f"The AppImage {name} has the SHA-256 {digest}, not the {sums[name]} that runtime.sha256 keeps.")
    return folder / name


def lay_out_appimage(source, files, machine, folder):
    # The files an AppImage packs (#4966): the game's in a folder of their own, what tells one build's from another's, the
    # program that lays them out beside the AppImage and runs them (tools/appimage/AppRun), and what a desktop shows of it.
    programs = linux_programs(machine)
    game = folder / "game"
    told = hashlib.sha256()
    for path in sorted(files):
        name = path.relative_to(source)
        laid = game / name
        laid.parent.mkdir(parents=True, exist_ok=True)
        shutil.copyfile(path, laid)
        laid.chmod(0o755 if name.as_posix() in programs else 0o644)
        told.update(name.as_posix().encode() + b"\0" + hashlib.sha256(path.read_bytes()).digest())
    (folder / "build").write_text(told.hexdigest() + "\n", encoding="utf-8", newline="\n")
    (folder / "AppRun").write_bytes((APPIMAGE_FOLDER / "AppRun").read_bytes().replace(b"\r\n", b"\n"))
    (folder / "AppRun").chmod(0o755)
    (folder / "SuperMetroidRebirth.desktop").write_bytes((APPIMAGE_FOLDER / "SuperMetroidRebirth.desktop").read_bytes().replace(b"\r\n", b"\n"))
    for icon in ("SuperMetroidRebirth.png", ".DirIcon"):
        shutil.copyfile(APPIMAGE_ICON, folder / icon)


def appimage_folder(source, target, files):
    # An AppImage is its runtime with a SquashFS of its files after it.
    machine = linux_machine(target.name)
    with tempfile.TemporaryDirectory() as made:
        made = Path(made)
        folder = made / "AppDir"
        folder.mkdir()
        lay_out_appimage(source, files, machine, folder)
        packed = made / "files.squashfs"
        subprocess.run(["mksquashfs", str(folder), str(packed), "-root-owned", "-noappend", "-comp", "zstd", "-quiet", "-no-progress"], check=True)
        with open(target, "wb") as image:
            image.write(appimage_runtime(machine, made).read_bytes())
            image.write(packed.read_bytes())
    target.chmod(0o755)


# How the files of a computer's build are put into its download, by what the download's name ends in.
PACKERS = {".tar.gz": tar_folder, ".AppImage": appimage_folder, ".zip": zip_folder}


def package(kind, source, output):
    if kind not in ARTIFACTS:
        raise ValueError(f"Unknown artifact: {kind}")
    source, output = Path(source), Path(output)
    output.mkdir(parents=True, exist_ok=True)
    target = output / ARTIFACTS[kind]
    if kind in REBIRTH_DESKTOP_FILES:
        files = [p for p in source.rglob("*") if p.is_file()]
        check_names(str(p.relative_to(source)) for p in files)
        for name in REBIRTH_DESKTOP_FILES[kind]:
            if not (source / name).is_file():
                raise ValueError(f"Rebirth export is missing {name}.")
        if (source / "assets").exists():
            raise ValueError("Rebirth export carries an assets folder; the game's assets never ship.")
        check_compiled_ahead_of_time(files)
        next(packs for ending, packs in PACKERS.items() if target.name.endswith(ending))(source, target, files)
    else:
        check_archive(source)
        check_android_carries_no_symbols(source)
        shutil.copyfile(source, target)
    check_archive(target)
    print(f"Verified game-data-free artifact: {target.name}")


def check_android_carries_no_symbols(apk):
    with zipfile.ZipFile(apk) as archive:
        carried = [name for name in archive.namelist()
                   if name.startswith(ANDROID_PUBLISHED) and name.lower().endswith((".dbg", ".pdb", ".xml"))]
    if carried:
        raise ValueError(f"The APK carries debug symbols or documentation: {', '.join(carried)}")


def check_symbols(build, path):
    magic = SYMBOLS[build][1]
    with gzip.open(path, "rb") as symbols:
        if symbols.read(len(magic)) != magic:
            raise ValueError(f"{Path(path).name} is not a compressed file of the {build} build's symbols.")
        while symbols.read(1 << 20):
            pass


def package_symbols(build, source, output):
    name, magic = SYMBOLS[build]
    source, output = Path(source), Path(output)
    with source.open("rb") as raw:
        if raw.read(len(magic)) != magic:
            raise ValueError(f"{source} is not a file of the {build} build's symbols.")
    output.mkdir(parents=True, exist_ok=True)
    target = output / name
    with source.open("rb") as raw, gzip.open(target, "wb", compresslevel=9) as packed:
        shutil.copyfileobj(raw, packed)
    check_symbols(build, target)
    print(f"Verified the {build} build's symbols: {target.name}")


# The Android game runs on our own build of Godot's engine (#4818): the release of our fork, MrJackSpade/godot, built
# with the build profile the game's repository writes (tools/android-engine/BuildProfile.cs), its files checked
# against tools/android-engine/engine.sha256. See docs/releases.md.
ANDROID_ENGINE_REPO = "MrJackSpade/godot"
ANDROID_ENGINE_RELEASE = "rebirth-4.7.2-android-engine-7"
ANDROID_ENGINE_FOLDER = Path(__file__).resolve().parent / "android-engine"
ANDROID_ENGINE_PROFILE = "rebirth.gdbuild"
ANDROID_ENGINE_PACKAGE = "libs/release/godot-lib.template_release.aar"
ANDROID_ENGINE_LIBRARIES = ("libgodot_android.so", "libc++_shared.so")


# The desktop games run on our own builds of Godot's C# release templates, releases of our fork, MrJackSpade/godot,
# each checked against the sum the repository keeps (tools/<system>-template/template.sha256). See docs/releases.md.
# Windows (#4864), from rebirth-4.7.2-windows-template: its native file dialog is modal to the window that opened it,
# its OpenGL 2D renderer gives a material's textures units of their own (#4918), and SDL lets go of a removed controller
# (#4754). Linux (#4946, for ARM64 #4810), from rebirth-4.7.2-linux-template: SDL lets go of a removed controller (#4754).
DESKTOP_TEMPLATES = {
    "windows": ("rebirth-4.7.2-windows-template-4", "windows_release_x86_64.exe"),
    "linux": ("rebirth-4.7.2-linux-template-1", "linux_release.x86_64"),
    "linux-arm64": ("rebirth-4.7.2-linux-template-2", "linux_release.arm64"),
}


def fetch_template(system, folder):
    # Downloads the template of `system` (windows, linux or linux-arm64) into `folder`, the game's godot/.rebirth-engine, whose file
    # the system's preset names as its release template (export_presets.cfg), and checks it against the sum the
    # repository keeps. Without it the system's export fails: it is never built on Godot's own template.
    release, file = DESKTOP_TEMPLATES[system]
    folder = Path(folder)
    folder.mkdir(parents=True, exist_ok=True)
    gh("release", "download", release, "--repo", ANDROID_ENGINE_REPO, "--pattern", file, "--dir", str(folder), "--clobber")
    sums = Path(__file__).resolve().parent / f"{system}-template" / "template.sha256"
    expected = sums.read_text(encoding="utf-8").split()[0]
    digest = hashlib.sha256((folder / file).read_bytes()).hexdigest()
    if digest != expected:
        raise ValueError(f"{release}'s {file} has the SHA-256 {digest}, not the {expected} that {sums.name} keeps.")
    print(f"{system} template {release} fetched and checked: {folder / file}")


# The Android game's Gradle build runs offline, from every dependency its export uses and Gradle's own distribution, as
# our fork's workflow fetched them once from an empty Gradle home (rebirth_android_gradle.yml): a release never asks
# Maven Central, whose rate limit (429) failed one. The archive is checked against tools/android-gradle/gradle.sha256.
# See docs/releases.md.
ANDROID_GRADLE_RELEASE = "rebirth-gradle-4.7.2-1"
ANDROID_GRADLE_FOLDER = Path(__file__).resolve().parent / "android-gradle"
ANDROID_GRADLE_ARCHIVE = "android-gradle.tar.gz"
# Put in the Gradle home's init.d, it has every build there run offline.
ANDROID_GRADLE_OFFLINE = "// Every build runs offline, from the dependencies the release unpacked here (tools/release.py).\ngradle.startParameter.offline = true\n"


def install_android_gradle(gradle_home):
    # Downloads the archive, checks it against the sum the repository keeps, unpacks it into `gradle_home`, and has every
    # build there run offline.
    gradle_home = Path(gradle_home)
    gradle_home.mkdir(parents=True, exist_ok=True)
    with tempfile.TemporaryDirectory() as fetched:
        gh("release", "download", ANDROID_GRADLE_RELEASE, "--repo", ANDROID_ENGINE_REPO, "--pattern", ANDROID_GRADLE_ARCHIVE,
           "--dir", fetched, "--clobber")
        archive = Path(fetched) / ANDROID_GRADLE_ARCHIVE
        expected = (ANDROID_GRADLE_FOLDER / "gradle.sha256").read_text(encoding="utf-8").split()[0]
        digest = hashlib.sha256(archive.read_bytes()).hexdigest()
        if digest != expected:
            raise ValueError(f"{ANDROID_GRADLE_RELEASE}'s {ANDROID_GRADLE_ARCHIVE} has the SHA-256 {digest}, not the {expected} that gradle.sha256 keeps.")
        with tarfile.open(archive) as packed:
            packed.extractall(gradle_home, filter="data")
    init = gradle_home / "init.d"
    init.mkdir(exist_ok=True)
    (init / "rebirth-offline.gradle").write_text(ANDROID_GRADLE_OFFLINE, encoding="utf-8")
    print(f"Gradle dependencies {ANDROID_GRADLE_RELEASE} fetched, checked and unpacked into {gradle_home}; builds there run offline")


def rewrite_zip(data, replace):
    # The same archive, entry for entry with the same names, dates and compression, but for the entries
    # `replace` gives new bytes: replace(name, old bytes) returns the bytes to keep.
    rebuilt = io.BytesIO()
    with zipfile.ZipFile(io.BytesIO(data)) as source, zipfile.ZipFile(rebuilt, "w") as target:
        for info in source.infolist():
            target.writestr(info, replace(info.filename, source.read(info)))
    return rebuilt.getvalue()


def fetch_android_engine(folder):
    # Downloads the engine's release into `folder` and checks every file against the sums the repository keeps; the
    # profile it was built with must be the repository's own, so the engine leaves out only what the game does not use.
    folder = Path(folder)
    folder.mkdir(parents=True, exist_ok=True)
    names = (*ANDROID_ENGINE_LIBRARIES, ANDROID_ENGINE_PROFILE)
    patterns = [argument for name in names for argument in ("--pattern", name)]
    gh("release", "download", ANDROID_ENGINE_RELEASE, "--repo", ANDROID_ENGINE_REPO, *patterns, "--dir", str(folder), "--clobber")
    sums = {}
    for line in (ANDROID_ENGINE_FOLDER / "engine.sha256").read_text(encoding="utf-8").splitlines():
        digest, name = line.split(maxsplit=1)
        sums[name.lstrip("*")] = digest
    for name in names:
        digest = hashlib.sha256((folder / name).read_bytes()).hexdigest()
        if sums.get(name) != digest:
            raise ValueError(f"{ANDROID_ENGINE_RELEASE}'s {name} has the SHA-256 {digest}, not the {sums.get(name)} that engine.sha256 keeps.")
    if (folder / ANDROID_ENGINE_PROFILE).read_bytes() != (ANDROID_ENGINE_FOLDER / ANDROID_ENGINE_PROFILE).read_bytes():
        raise ValueError(f"{ANDROID_ENGINE_RELEASE} was built with another profile than tools/android-engine/{ANDROID_ENGINE_PROFILE}.")
    print(f"Android engine {ANDROID_ENGINE_RELEASE} fetched and checked: {', '.join(names)}")


def swap_android_engine(template, engine):
    # The engine goes into the export templates' Android build template (android_source.zip), in place of Godot's
    # arm64 libraries inside the release library package the game's gradle build is made from (#4796, #4818).
    template, engine = Path(template), Path(engine)
    ours = {name: (engine / name).read_bytes() for name in ANDROID_ENGINE_LIBRARIES}
    swapped = []

    def in_package(name, data):
        library = name.removeprefix("jni/arm64-v8a/")
        if library != name and library in ours:
            swapped.append(library)
            return ours[library]
        return data

    def in_template(name, data):
        return rewrite_zip(data, in_package) if name == ANDROID_ENGINE_PACKAGE else data

    rebuilt = rewrite_zip(template.read_bytes(), in_template)
    if sorted(swapped) != sorted(ANDROID_ENGINE_LIBRARIES):
        raise ValueError(f"The Android build template's {ANDROID_ENGINE_PACKAGE} should hold each of "
                         f"{', '.join(ANDROID_ENGINE_LIBRARIES)} once for arm64; it held {sorted(swapped)}.")
    template.write_bytes(rebuilt)
    print(f"Android engine swapped into {template.name}: {', '.join(ANDROID_ENGINE_LIBRARIES)}")


def prepare_android_template(source, folder, out):
    # Godot's Android build template `source` with our engine in it, written to `out`, the game's
    # godot/.rebirth-engine/android_source.zip, which the Android presets name as their source template
    # (export_presets.cfg). Without it the Android export fails: it is never built on Godot's own engine.
    fetch_android_engine(folder)
    out = Path(out)
    out.parent.mkdir(parents=True, exist_ok=True)
    shutil.copyfile(source, out)
    swap_android_engine(out, folder)


def stamp_android(presets, version_name, code):
    # The Android package's version is the release's: Android takes an update only with a higher code. Only the game's
    # own preset, "Android", is stamped: the movie's ("Android Movie", #4815) is never released.
    if not TAG.fullmatch("v" + version_name) or not re.fullmatch(r"[1-9]\d*", code):
        raise ValueError("The Android version must be the release's version and a positive whole code.")
    path = Path(presets)
    text = path.read_text(encoding="utf-8")
    named = re.search(r'(?m)^\[preset\.(\d+)\]\n(?:(?!\[)[^\n]*\n)*?name="Android"\n', text)
    if named is None:
        raise ValueError('The export presets have no preset named "Android".')
    options = re.search(rf"(?ms)^\[preset\.{named.group(1)}\.options\]\n.*?(?=^\[|\Z)", text)
    if options is None:
        raise ValueError('The "Android" preset has no options.')
    section = options.group(0)
    for key, value in (("version/code", code), ("version/name", f'"{version_name}"')):
        section, count = re.subn(rf"(?m)^{re.escape(key)}=.*$", f"{key}={value}", section)
        if count != 1:
            raise ValueError(f'The "Android" preset sets {key} {count} times; exactly once is expected.')
    path.write_text(text[:options.start()] + section + text[options.end():], encoding="utf-8")
    print(f"Android version {version_name} ({code})")


def stamp_windows(presets, version_name, code):
    # The Windows executable's version is the release's, as Windows reads one: four numbers, the last the release's
    # code. Godot cannot make one of a prerelease's name (1.2.3-unstable.7), and would write 1.0.0.0 (#4777).
    match = TAG.fullmatch("v" + version_name)
    if not match or not re.fullmatch(r"[1-9]\d*", code):
        raise ValueError("The Windows version must be the release's version and a positive whole code.")
    numbers = [*match.group(1, 2, 3), code]
    if any(int(n) > 65535 for n in numbers):
        raise ValueError(f"A Windows version number holds at most 65535: {'.'.join(numbers)}.")
    windows_version = ".".join(numbers)
    path = Path(presets)
    text = path.read_text(encoding="utf-8")
    if re.search(r"(?m)^application/(file|product)_version=", text):
        raise ValueError("The export presets already carry a Windows version; it is stamped only by a release.")
    text, count = re.subn(r"(?m)^(application/modify_resources=true)$",
                          lambda m: f'{m.group(1)}\napplication/file_version="{windows_version}"'
                                    f'\napplication/product_version="{windows_version}"', text)
    if count != 1:
        raise ValueError(f"The export presets modify an executable's resources {count} times; exactly one Windows preset is expected.")
    path.write_text(text, encoding="utf-8")
    print(f"Windows version {windows_version}")


def stamp_version(project, version_name):
    # The Godot game's version is the release's, which it compares with GitHub's full releases for its title's UPDATE (#4586).
    if not TAG.fullmatch("v" + version_name):
        raise ValueError("The game's version must be the release's version.")
    path = Path(project)
    text = path.read_text(encoding="utf-8")
    if re.search(r"(?m)^config/version=", text):
        raise ValueError("The project already carries a version; it is stamped only by a release.")
    text, count = re.subn(r"(?m)^(config/name=.*)$", lambda m: f'{m.group(1)}\nconfig/version="{version_name}"', text)
    if count != 1:
        raise ValueError(f"The project names itself {count} times; exactly one [application] config/name is expected.")
    path.write_text(text, encoding="utf-8")
    print(f"Game version {version_name}")


def android_tool(name):
    # The newest build tools of the SDK the runner names; apksigner is a script, a batch file on Windows.
    builds = sorted((Path(os.environ["ANDROID_HOME"]) / "build-tools").iterdir(),
                    key=lambda p: [int(n) if n.isdigit() else 0 for n in re.split(r"[.-]", p.name)])
    if not builds:
        raise ValueError("The Android SDK has no build tools.")
    for candidate in (builds[-1] / name, builds[-1] / f"{name}.bat", builds[-1] / f"{name}.exe"):
        if candidate.is_file():
            return str(candidate)
    raise ValueError(f"The Android SDK's build tools have no {name}.")


def run_tool(*args):
    # A batch file is not something Windows starts by itself.
    command = ["cmd", "/c", *args] if args[0].endswith(".bat") else list(args)
    result = subprocess.run(command, text=True, capture_output=True)
    if result.returncode:
        raise RuntimeError(f"{Path(args[0]).name} failed: {(result.stderr or result.stdout).strip()}")
    return result.stdout


def sign_android(unsigned, signed):
    # The release key is held in the repository's Actions secrets and reaches this process only through its
    # environment. It is written to a file of its own for the signing and removed again whatever happens; the
    # passwords are handed to apksigner by the names of their variables, never on a command line.
    for name in ("ANDROID_KEYSTORE_BASE64", "ANDROID_KEY_ALIAS", "ANDROID_KEY_PASSWORD", "ANDROID_STORE_PASSWORD"):
        if not os.environ.get(name):
            raise ValueError(f"The Android signing secret {name} is not set.")
    unsigned, signed = Path(unsigned), Path(signed)
    aligned = signed.with_name(signed.stem + ".aligned.apk")
    keystore = Path(tempfile.mkdtemp(prefix="release-key-")) / "release.jks"
    try:
        keystore.write_bytes(base64.b64decode(os.environ["ANDROID_KEYSTORE_BASE64"], validate=True))
        run_tool(android_tool("zipalign"), "-f", "-p", "4", str(unsigned), str(aligned))
        run_tool(android_tool("apksigner"), "sign", "--ks", str(keystore), "--ks-key-alias", os.environ["ANDROID_KEY_ALIAS"],
                 "--ks-pass", "env:ANDROID_STORE_PASSWORD", "--key-pass", "env:ANDROID_KEY_PASSWORD",
                 "--out", str(signed), str(aligned))
    finally:
        shutil.rmtree(keystore.parent, ignore_errors=False)
        if aligned.exists():
            aligned.unlink()
    report = run_tool(android_tool("apksigner"), "verify", "--verbose", str(signed))
    if "Verifies" not in report:
        raise ValueError("The signed Android package does not verify.")
    print(f"Signed and verified: {signed.name}")


def gh(*args, data=None, optional=False):
    result = subprocess.run(["gh", *args], input=data, text=True, capture_output=True)
    if result.returncode:
        if optional and "not found" in result.stderr.lower():
            return None
        raise RuntimeError(f"GitHub command failed ({args[0]}): {result.stderr.strip()}")
    return result.stdout


def release_info(tag):
    result = gh("release", "view", tag, "--json", "databaseId,tagName,body,url,isDraft,assets", optional=True)
    return json.loads(result) if result else None


def set_body(release, body):
    repo = os.environ["GH_REPO"]
    gh("api", "--method", "PATCH", f"repos/{repo}/releases/{release['databaseId']}", "--input", "-",
       data=json.dumps({"tag_name": release["tagName"], "body": body}))
    release["body"] = body


def publish(directory):
    tag = os.environ["RELEASE_TAG"]
    version(tag)
    root = Path(directory)
    # A release carries Rebirth for Windows, Linux and Android (#3258, #4708).
    assets = [root / name for name in ARTIFACTS.values()]
    for asset in assets:
        check_archive(asset)
    check_android_carries_no_symbols(root / ARTIFACTS["rebirth-android"])
    for build, (name, _) in SYMBOLS.items():
        check_symbols(build, root / name)
        assets.append(root / name)
    checksums = root / "SHA256SUMS.txt"
    checksums.write_text("".join(f"{hashlib.sha256(p.read_bytes()).hexdigest()}  {p.name}\n" for p in assets), encoding="utf-8")
    assets.append(checksums)
    release = release_info(tag)
    if release and not release["isDraft"]:
        # Published versions are immutable. A rerun can retry the announcement without replacing binaries.
        required = {p.name for p in assets}
        if not required.issubset({a["name"] for a in release["assets"]}):
            raise ValueError("Published release is missing required assets; inspect it before retrying.")
        print(f"Release already published: {release['url']}")
        return
    if not release:
        gh("release", "create", tag, "--verify-tag", "--draft", "--title", tag, "--generate-notes")
        release = release_info(tag)
        set_body(release, (release["body"] or "") + "\n\nDownloads: "
                 "Rebirth for Windows x64 (ZIP), Linux x86_64 and ARM64 (each an AppImage, or a tar.gz) and Android arm64 (APK, with its performance diagnostic as an APK of its own), and the Windows and Android "
                 "builds' debug symbols, which name the game's frames in a crash report or diagnostic. No game assets are "
                 "bundled: each is set up "
                 "from your own ROM, as the setup notes in its download say.\n")
    gh("release", "upload", tag, *(str(p) for p in assets), "--clobber")
    args = ["release", "edit", tag, "--tag", tag, "--draft=false"]
    args.append("--prerelease" if "-" in tag else "--latest")
    gh(*args)
    print(f"Published {tag} with the verified Rebirth builds and SHA-256 checksums.")


def webhook_request(url, method="GET", payload=None):
    request = urllib.request.Request(url, method=method, headers={"Content-Type": "application/json", "User-Agent": "SuperMetroid-Release/1.0"},
                                     data=json.dumps(payload).encode() if payload is not None else None)
    try:
        with urllib.request.urlopen(request, timeout=30) as response:
            return json.load(response)
    except urllib.error.HTTPError as error:
        # URLs contain the credential. Never print the exception, request URL, or response body.
        raise RuntimeError(f"Discord request failed with HTTP {error.code}; inspect the release receipt before retrying.") from None
    except (urllib.error.URLError, TimeoutError):
        raise RuntimeError("Discord delivery could not be confirmed; inspect the release receipt before retrying.") from None


def receipt_body(body, receipt):
    return RECEIPT.sub("", body).rstrip() + "\n\n<!-- discord-release: " + json.dumps(receipt, separators=(",", ":")) + " -->\n"


def notification_payload(tag, url):
    version(tag)
    return {"content": f"**Super Metroid {tag} is available**\nDownloads for Windows, Linux and Android:\n{url}",
            "allowed_mentions": {"parse": []}, "flags": 4}


def announcement_channel(tag):
    # A test release (a tag with a pre-release suffix, published as a GitHub pre-release) is announced in the test
    # releases channel, a full release in the releases channel.
    prefix = "DISCORD_TEST_RELEASES" if "-" in tag else "DISCORD_RELEASES"
    url = os.environ.get(f"{prefix}_WEBHOOK_URL", "").strip()
    channel = os.environ.get(f"{prefix}_CHANNEL_ID", "").strip()
    if not url or not channel:
        raise ValueError(f"Configure {prefix}_WEBHOOK_URL secret and {prefix}_CHANNEL_ID variable. The GitHub release is already published.")
    return url, channel


def notify():
    tag = os.environ["RELEASE_TAG"]
    version(tag)
    url, channel = announcement_channel(tag)
    parsed = urllib.parse.urlsplit(url)
    if (parsed.scheme != "https" or parsed.netloc != "discord.com" or parsed.query or parsed.fragment
            or not re.fullmatch(r"/api/webhooks/\d+/[A-Za-z0-9_-]+", parsed.path)):
        raise ValueError("Expected a standard discord.com webhook URL.")
    info = webhook_request(url)
    if str(info.get("guild_id")) != GUILD_ID or str(info.get("channel_id")) != channel:
        raise ValueError("Release webhook destination does not match the configured server/channel.")
    release = release_info(tag)
    if not release or release["isDraft"]:
        raise ValueError("Only a published release can be announced.")
    match = RECEIPT.search(release["body"] or "")
    receipt = json.loads(match.group(1)) if match else None
    payload = notification_payload(tag, release["url"])
    if receipt:
        if receipt.get("status") != "sent":
            raise ValueError("An earlier Discord attempt has uncertain delivery. Reconcile its release-body receipt before retrying; see docs/releases.md.")
        message_id = str(receipt.get("message_id", ""))
        if not message_id.isdigit() or receipt.get("webhook_id") != str(info["id"]):
            raise ValueError("Discord receipt does not match this webhook.")
        message = webhook_request(url + "/messages/" + message_id, "PATCH", payload)
    else:
        receipt = {"status": "pending", "webhook_id": str(info["id"]), "run_id": os.environ.get("GITHUB_RUN_ID", "local")}
        set_body(release, receipt_body(release["body"] or "", receipt))
        message = webhook_request(url + "?wait=true", "POST", payload)
    if str(message.get("channel_id")) != channel or not str(message.get("id", "")).isdigit():
        raise ValueError("Discord response did not confirm delivery in the configured channel.")
    receipt.update(status="sent", message_id=str(message["id"]))
    set_body(release, receipt_body(release["body"] or "", receipt))
    print(f"Discord release announcement confirmed: message {message['id']}.")


def main():
    command = sys.argv[1]
    if command == "version":
        run = int(os.environ["RELEASE_RUN"])
        tag = os.environ["RELEASE_REF"].removeprefix("refs/tags/") if os.environ["RELEASE_EVENT"] == "push" else f"v0.0.0-ci.{run}"
        values = f"tag={tag}\nversion={version(tag)}\ncode={run + 1}\n"
        with open(os.environ["GITHUB_OUTPUT"], "a", encoding="utf-8") as output:
            output.write(values)
    elif command == "package-symbols":
        package_symbols(*sys.argv[2:])
    elif command.startswith("package-"):
        package(command.removeprefix("package-"), *sys.argv[2:])
    elif command == "stamp-version":
        stamp_version(*sys.argv[2:])
    elif command == "stamp-android":
        stamp_android(*sys.argv[2:])
    elif command == "stamp-windows":
        stamp_windows(*sys.argv[2:])
    elif command == "prepare-android-template":
        prepare_android_template(*sys.argv[2:])
    elif command == "fetch-template":
        fetch_template(*sys.argv[2:])
    elif command == "install-android-gradle":
        install_android_gradle(*sys.argv[2:])
    elif command == "sign-android":
        sign_android(*sys.argv[2:])
    elif command == "publish":
        publish(sys.argv[2])
    elif command == "notify":
        notify()
    else:
        raise ValueError("Unknown release command.")


if __name__ == "__main__":
    try:
        main()
    except Exception as error:
        print(f"Release error: {error}", file=sys.stderr)
        sys.exit(1)
