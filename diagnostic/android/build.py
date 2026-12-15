"""Builds the frame-time diagnostic for Android (#4942), unsigned: python diagnostic/android/build.py VERSION CODE OUT.apk

It is plain Java on Android's own classes, so the SDK's tools alone make it; ANDROID_HOME names the SDK, JAVA_HOME the JDK.
"""
import os
import shutil
import sys
import tempfile
import zipfile
from pathlib import Path

HERE = Path(__file__).resolve().parent
ROOT = HERE.parent.parent
sys.path.insert(0, str(ROOT / "tools"))
from release import android_tool, run_tool  # noqa: E402

PLATFORM = "android-36"
ICON = ROOT / "godot/game/icon/launcher_192.png"


def build(version, code, out):
    android = str(Path(os.environ["ANDROID_HOME"]) / "platforms" / PLATFORM / "android.jar")
    java = Path(os.environ["JAVA_HOME"]) / "bin"
    out = Path(out).resolve()
    out.parent.mkdir(parents=True, exist_ok=True)
    with tempfile.TemporaryDirectory(prefix="diagnostic-") as made:
        made = Path(made)
        shutil.copytree(HERE / "res", made / "res")
        (made / "res/mipmap").mkdir()
        shutil.copyfile(ICON, made / "res/mipmap/icon.png")
        run_tool(android_tool("aapt2"), "compile", "--dir", str(made / "res"), "-o", str(made / "res.zip"))
        run_tool(android_tool("aapt2"), "link", "-I", android, "--manifest", str(HERE / "AndroidManifest.xml"),
                 "--version-code", code, "--version-name", version, "--java", str(made / "gen"), "-o", str(out), str(made / "res.zip"))
        sources = [str(path) for folder in (HERE / "java", made / "gen") for path in sorted(folder.rglob("*.java"))]
        run_tool(str(java / "javac"), "--release", "11", "-encoding", "UTF-8", "-classpath", android, "-d", str(made / "classes"), *sources)
        run_tool(str(java / "jar"), "cf", str(made / "classes.jar"), "-C", str(made / "classes"), ".")
        run_tool(android_tool("d8"), "--release", "--min-api", "26", "--lib", android, "--output", str(made), str(made / "classes.jar"))
        with zipfile.ZipFile(out, "a", zipfile.ZIP_DEFLATED) as apk:
            apk.write(made / "classes.dex", "classes.dex")
    print(f"Built {out.name}, version {version} ({code}), {out.stat().st_size} bytes")


if __name__ == "__main__":
    if len(sys.argv) != 4:
        sys.exit(__doc__)
    build(*sys.argv[1:])
