import importlib.util
import io
import json
import os
from pathlib import Path
import tarfile
import tempfile
import unittest
from unittest.mock import patch
import zipfile

spec = importlib.util.spec_from_file_location("release", Path(__file__).resolve().parents[1] / "tools/release.py")
release = importlib.util.module_from_spec(spec)
spec.loader.exec_module(release)


class ReleaseTests(unittest.TestCase):
    def test_rebirth_windows_package_needs_its_files_and_carries_no_assets(self):
        with tempfile.TemporaryDirectory() as root:
            source = Path(root) / "export"
            source.mkdir()
            (source / "SuperMetroidRebirth.exe").write_bytes(b"synthetic executable")
            with self.assertRaisesRegex(ValueError, "missing SuperMetroidRebirthAssets.exe"):
                release.package("rebirth-windows", source, Path(root) / "out")
            (source / "SuperMetroidRebirthAssets.exe").write_bytes(b"synthetic tool")
            with self.assertRaisesRegex(ValueError, "missing SuperMetroidRebirthDiagnostic.exe"):
                release.package("rebirth-windows", source, Path(root) / "out")
            (source / "SuperMetroidRebirthDiagnostic.exe").write_bytes(b"synthetic diagnostic")
            (source / "REBIRTH-SETUP.md").write_text("setup")
            (source / "CREDITS.md").write_text("credits")
            with self.assertRaisesRegex(ValueError, "missing recomplauncher.json"):
                release.package("rebirth-windows", source, Path(root) / "out")
            (source / "recomplauncher.json").write_text("{}")
            release.package("rebirth-windows", source, Path(root) / "out")
            with zipfile.ZipFile(Path(root) / "out/SuperMetroid-Rebirth-windows-x64.zip") as archive:
                self.assertEqual(sorted(archive.namelist()), sorted(release.REBIRTH_WINDOWS_FILES))
            (source / "assets").mkdir()
            (source / "assets/room.json").write_text("{}")
            with self.assertRaisesRegex(ValueError, "never ship"):
                release.package("rebirth-windows", source, Path(root) / "out")
            with self.assertRaisesRegex(ValueError, "Unknown artifact"):
                release.package("windows", source, Path(root) / "out")

    def test_rebirth_linux_package_lets_only_its_programs_run(self):
        with tempfile.TemporaryDirectory() as root:
            source = Path(root) / "export"
            (source / "data_Engine_linuxbsd_x86_64").mkdir(parents=True)
            (source / "SuperMetroidRebirth.x86_64").write_bytes(b"synthetic executable")
            with self.assertRaisesRegex(ValueError, "missing SuperMetroidRebirthAssets"):
                release.package("rebirth-linux-x86_64", source, Path(root) / "out")
            (source / "SuperMetroidRebirthAssets").write_bytes(b"synthetic tool")
            (source / "REBIRTH-SETUP.md").write_text("setup")
            (source / "CREDITS.md").write_text("credits")
            (source / "data_Engine_linuxbsd_x86_64/SuperMetroidRebirth.dll").write_bytes(b"synthetic")
            release.package("rebirth-linux-x86_64", source, Path(root) / "out")
            with tarfile.open(Path(root) / "out/SuperMetroid-Rebirth-linux-x86_64.tar.gz") as archive:
                modes = {member.name: member.mode for member in archive.getmembers()}
            self.assertEqual(modes, {
                "data_Engine_linuxbsd_x86_64": 0o755,
                "data_Engine_linuxbsd_x86_64/SuperMetroidRebirth.dll": 0o644,
                "SuperMetroidRebirth.x86_64": 0o755, "SuperMetroidRebirthAssets": 0o755,
                "REBIRTH-SETUP.md": 0o644, "CREDITS.md": 0o644})
            (source / "assets").mkdir()
            (source / "assets/room.json").write_text("{}")
            with self.assertRaisesRegex(ValueError, "never ship"):
                release.package("rebirth-linux-x86_64", source, Path(root) / "out")

    def test_appimage_lays_the_game_out_beside_itself_and_runs_it(self):
        with tempfile.TemporaryDirectory() as root:
            source, folder = Path(root) / "export", Path(root) / "AppDir"
            (source / "data_Engine_linuxbsd_arm64").mkdir(parents=True)
            folder.mkdir()
            for name in (*release.REBIRTH_DESKTOP_FILES["rebirth-appimage-arm64"], "data_Engine_linuxbsd_arm64/Engine.so"):
                (source / name).write_text(name)
            files = [p for p in source.rglob("*") if p.is_file()]
            release.lay_out_appimage(source, files, "arm64", folder)
            first = (folder / "build").read_text()
            self.assertEqual((folder / "game/data_Engine_linuxbsd_arm64/Engine.so").read_text(), "data_Engine_linuxbsd_arm64/Engine.so")
            self.assertNotIn(b"\r", (folder / "AppRun").read_bytes())
            (source / "SuperMetroidRebirth.arm64").write_text("another build")
            release.lay_out_appimage(source, files, "arm64", folder)
            self.assertNotEqual((folder / "build").read_text(), first, "another build is told from the first")

    def test_an_appimage_is_told_by_its_marks(self):
        with tempfile.TemporaryDirectory() as root:
            image = Path(root) / release.ARTIFACTS["rebirth-appimage-x86_64"]
            image.write_bytes(b"\x7fELF" + bytes(4) + b"AI\x02" + bytes(100))
            release.check_archive(image)
            image.write_bytes(b"\x7fELF" + bytes(107))
            with self.assertRaisesRegex(ValueError, "not an AppImage"):
                release.check_archive(image)

    def test_linux_archive_rejects_wrong_leave_to_run_and_links(self):
        cases = [("CREDITS.md", 0o755, tarfile.REGTYPE, "leave to run"),
                 ("SuperMetroidRebirth.x86_64", 0o644, tarfile.REGTYPE, "leave to run"),
                 ("link", 0o777, tarfile.SYMTYPE, "other than files")]
        for name, mode, kind, message in cases:
            with tempfile.TemporaryDirectory() as root:
                path = Path(root) / "SuperMetroid-Rebirth-linux-x86_64.tar.gz"
                with tarfile.open(path, "w:gz") as archive:
                    for program in release.linux_programs("x86_64"):
                        if program != name:
                            info = tarfile.TarInfo(program)
                            info.mode = 0o755
                            archive.addfile(info)
                    info = tarfile.TarInfo(name)
                    info.mode, info.type = mode, kind
                    if kind == tarfile.SYMTYPE:
                        info.linkname = "/etc/passwd"
                    archive.addfile(info)
                with self.assertRaisesRegex(ValueError, message):
                    release.check_archive(path)

    def test_recomplauncher_file_starts_a_program_the_rebirth_zip_ships(self):
        manifest = json.loads((Path(__file__).resolve().parents[1] / "godot/recomplauncher.json").read_text(encoding="utf-8"))
        self.assertEqual(manifest["format"], 1)
        self.assertEqual(manifest["start"]["program"], ["SuperMetroidRebirth.exe"])
        self.assertIn(manifest["start"]["program"][0], release.REBIRTH_WINDOWS_FILES)

    def test_android_version_is_stamped_once_and_only_from_a_release_version(self):
        game = '[preset.1]\n\nname="Android"\nplatform="Android"\n\n[preset.1.options]\n\nversion/code=1\nversion/name="0.0.0"\npackage/signed=false\n\n'
        movie = '[preset.3]\n\nname="Android Movie"\nplatform="Android"\n\n[preset.3.options]\n\nversion/code=1\nversion/name="0.0.0"\n'
        with tempfile.TemporaryDirectory() as root:
            presets = Path(root) / "export_presets.cfg"
            presets.write_text(game + movie)
            release.stamp_android(presets, "1.2.3-rc.1", "45")
            # Only the game's own preset is stamped: the movie's (#4815) is never released.
            self.assertEqual(presets.read_text(), game.replace("version/code=1", "version/code=45")
                             .replace('version/name="0.0.0"', 'version/name="1.2.3-rc.1"') + movie)
            for version, code in [("1.2", "45"), ("1.2.3", "0"), ("1.2.3", "4;x"), ('1.2.3"\nx', "4")]:
                with self.assertRaises(ValueError):
                    release.stamp_android(presets, version, code)
            presets.write_text(game.replace("version/code=1\n", "version/code=1\nversion/code=2\n"))
            with self.assertRaisesRegex(ValueError, "2 times"):
                release.stamp_android(presets, "1.2.3", "45")
            presets.write_text(movie)
            with self.assertRaisesRegex(ValueError, "no preset named"):
                release.stamp_android(presets, "1.2.3", "45")

    def test_android_symbols_are_kept_beside_an_apk_that_carries_none(self):
        with tempfile.TemporaryDirectory() as root:
            root = Path(root)
            symbols = root / "Engine.so.dbg"
            symbols.write_bytes(b"\x7fELF" + bytes(100000))
            release.package_symbols("android", symbols, root / "out")
            release.check_symbols("android", root / "out" / release.SYMBOLS["android"][0])
            (root / "not.dbg").write_bytes(b"MZ")
            with self.assertRaisesRegex(ValueError, "not a file of the android build's symbols"):
                release.package_symbols("android", root / "not.dbg", root / "out")

    def test_windows_symbols_are_kept_as_a_compressed_pdb(self):
        with tempfile.TemporaryDirectory() as root:
            root = Path(root)
            symbols = root / "Engine.pdb"
            symbols.write_bytes(b"Microsoft C/C++ MSF 7.00\r\n\x1aDS\0\0\0" + bytes(100000))
            release.package_symbols("windows", symbols, root / "out")
            release.check_symbols("windows", root / "out" / release.SYMBOLS["windows"][0])
            (root / "Engine.dll").write_bytes(b"MZ")
            with self.assertRaisesRegex(ValueError, "not a file of the windows build's symbols"):
                release.package_symbols("windows", root / "Engine.dll", root / "out")

            apk = root / "game.apk"
            with zipfile.ZipFile(apk, "w") as archive:
                archive.writestr("AndroidManifest.xml", "manifest")
                archive.writestr("res/layout/main.xml", "layout")
                archive.writestr("lib/arm64-v8a/libEngine.so", "game")
            release.package("rebirth-android", apk, root / "out")
            for carried in ("Engine.so.dbg", "Rebirth.Core.pdb", "Rebirth.Core.xml"):
                with zipfile.ZipFile(apk, "a") as archive:
                    archive.writestr(release.ANDROID_PUBLISHED + "arm64/" + carried, "debug")
                with self.assertRaisesRegex(ValueError, "debug symbols or documentation"):
                    release.package("rebirth-android", apk, root / "out")

    def test_android_engine_is_checked_and_swapped_into_the_build_template(self):
        with tempfile.TemporaryDirectory() as root:
            root = Path(root)
            package = io.BytesIO()
            with zipfile.ZipFile(package, "w") as aar:
                aar.writestr("jni/arm64-v8a/libgodot_android.so", "godot's engine")
                aar.writestr("jni/arm64-v8a/libc++_shared.so", "godot's c++")
                aar.writestr("classes.jar", "java")
            template = root / "android_source.zip"
            with zipfile.ZipFile(template, "w") as source:
                source.writestr(release.ANDROID_ENGINE_PACKAGE, package.getvalue())
                source.writestr("build.gradle", "gradle")
            engine = root / "engine"
            engine.mkdir()
            (engine / "libgodot_android.so").write_bytes(b"our engine")
            (engine / "libc++_shared.so").write_bytes(b"our c++")
            release.swap_android_engine(template, engine)
            with zipfile.ZipFile(template) as source, zipfile.ZipFile(io.BytesIO(source.read(release.ANDROID_ENGINE_PACKAGE))) as aar:
                self.assertEqual(aar.read("jni/arm64-v8a/libgodot_android.so"), b"our engine")
                self.assertEqual(aar.read("jni/arm64-v8a/libc++_shared.so"), b"our c++")
                self.assertEqual(aar.read("classes.jar"), b"java")
                self.assertEqual(source.read("build.gradle"), b"gradle")

            # A release whose files are not the ones the repository keeps the sums of is refused.
            kept = root / "kept"
            kept.mkdir()
            profile = b'{"type": "build_profile"}\n'
            (kept / release.ANDROID_ENGINE_PROFILE).write_bytes(profile)
            files = {"libgodot_android.so": b"our engine", "libc++_shared.so": b"our c++", release.ANDROID_ENGINE_PROFILE: profile}
            (kept / "engine.sha256").write_text("".join(f"{release.hashlib.sha256(data).hexdigest()}  {name}\n" for name, data in files.items()))

            def download(*args, **kwargs):
                folder = Path(args[args.index("--dir") + 1])
                for name, data in files.items():
                    (folder / name).write_bytes(data)
                return ""

            with patch.object(release, "ANDROID_ENGINE_FOLDER", kept), patch.object(release, "gh", side_effect=download):
                release.fetch_android_engine(root / "fetched")
                files["libgodot_android.so"] = b"another engine"
                with self.assertRaisesRegex(ValueError, "SHA-256"):
                    release.fetch_android_engine(root / "fetched")

    def test_windows_version_is_the_releases_numbers_and_code_stamped_once(self):
        with tempfile.TemporaryDirectory() as root:
            presets = Path(root) / "export_presets.cfg"
            presets.write_text('[preset.0.options]\napplication/modify_resources=true\napplication/icon="x"\n')
            release.stamp_windows(presets, "1.2.12-test.7", "45")
            self.assertEqual(presets.read_text(), '[preset.0.options]\napplication/modify_resources=true\n'
                                                  'application/file_version="1.2.12.45"\n'
                                                  'application/product_version="1.2.12.45"\napplication/icon="x"\n')
            with self.assertRaisesRegex(ValueError, "already carry"):
                release.stamp_windows(presets, "1.2.12", "46")
            presets.write_text('application/modify_resources=true\n')
            for version, code in [("1.2", "45"), ("1.2.3", "0"), ("1.2.3", "4;x"), ("1.2.3", "65536"), ("70000.0.0", "1")]:
                with self.assertRaises(ValueError):
                    release.stamp_windows(presets, version, code)
            presets.write_text('application/modify_resources=false\n')
            with self.assertRaisesRegex(ValueError, "0 times"):
                release.stamp_windows(presets, "1.2.3", "45")

    def test_tags_cannot_inject_commands_or_paths(self):
        self.assertEqual(release.version("v1.2.3-rc.1"), "1.2.3-rc.1")
        for tag in ["main", "v1.2", "v01.2.3", "v1.2.3\nattack", "v1.2.3/../../x", "v1.2.3;echo secret"]:
            with self.assertRaises(ValueError):
                release.version(tag)

    def test_private_payloads_are_rejected_in_both_archives(self):
        for name in ["assets/game/SuperMetroid.smc", "assets/audio/samples/a.wav", "assets/music/theme.ogg", "debug.keystore",
                     "x/../a", "save.srm",
                     "logs/SuperMetroid-session.zip", "logs/SuperMetroid-session.log"]:
            with tempfile.TemporaryDirectory() as root:
                path = Path(root) / "app.apk"
                with zipfile.ZipFile(path, "w") as archive:
                    archive.writestr(name, b"test")
                with self.assertRaises(ValueError):
                    release.check_archive(path)
        release.check_names(["SuperMetroidRebirth.exe", "lib/arm64-v8a/libaot-System.dll.so", "REBIRTH-SETUP.md"])

    def test_receipt_is_replaced_without_losing_release_notes(self):
        body = "Player-facing release notes.\n"
        body = release.receipt_body(body, {"status": "pending"})
        body = release.receipt_body(body, {"status": "sent", "message_id": "42"})
        self.assertEqual(len(release.RECEIPT.findall(body)), 1)
        self.assertIn("Player-facing release notes.", body)
        self.assertEqual(json.loads(release.RECEIPT.search(body).group(1))["message_id"], "42")

    def test_mentions_disabled(self):
        self.assertEqual(release.notification_payload("v1.0.0", "https://github.com/a/b/releases/tag/v1.0.0")["allowed_mentions"], {"parse": []})

    def test_notification_records_intent_before_post_and_edits_on_rerun(self):
        info = {"id": "123", "guild_id": release.GUILD_ID, "channel_id": "456"}
        published = {"databaseId": 1, "body": "Notes", "isDraft": False, "url": "https://github.com/a/b/releases/tag/v1.0.0"}
        calls = []

        def request(url, method="GET", payload=None):
            calls.append(method)
            if method == "GET":
                return info
            if method == "POST":
                self.assertIn('"status":"pending"', published["body"])
            return {"id": "789", "channel_id": "456"}

        def body(target, value):
            target["body"] = value

        env = {"DISCORD_RELEASES_WEBHOOK_URL": "https://discord.com/api/webhooks/123/test-token",
               "DISCORD_RELEASES_CHANNEL_ID": "456", "RELEASE_TAG": "v1.0.0"}
        with patch.dict(os.environ, env), patch.object(release, "webhook_request", side_effect=request), \
                patch.object(release, "release_info", return_value=published), patch.object(release, "set_body", side_effect=body):
            release.notify()
            release.notify()
            self.assertEqual(calls, ["GET", "POST", "GET", "PATCH"])
            published["body"] = release.receipt_body("Notes", {"status": "pending"})
            with self.assertRaisesRegex(ValueError, "uncertain"):
                release.notify()
            self.assertEqual(calls[-1], "GET")

    def test_wrong_channel_cannot_receive_announcement(self):
        env = {"DISCORD_RELEASES_WEBHOOK_URL": "https://discord.com/api/webhooks/123/test-token",
               "DISCORD_RELEASES_CHANNEL_ID": "456", "RELEASE_TAG": "v1.0.0"}
        with patch.dict(os.environ, env), patch.object(release, "webhook_request", return_value={"guild_id": release.GUILD_ID, "channel_id": "999"}) as request:
            with self.assertRaisesRegex(ValueError, "destination"):
                release.notify()
            self.assertEqual(request.call_count, 1)

    def test_test_releases_and_full_releases_go_to_their_own_channels(self):
        env = {"DISCORD_RELEASES_WEBHOOK_URL": "https://discord.com/api/webhooks/1/full",
               "DISCORD_RELEASES_CHANNEL_ID": "10",
               "DISCORD_TEST_RELEASES_WEBHOOK_URL": "https://discord.com/api/webhooks/2/test",
               "DISCORD_TEST_RELEASES_CHANNEL_ID": "20"}
        with patch.dict(os.environ, env):
            self.assertEqual(release.announcement_channel("v1.2.0"), ("https://discord.com/api/webhooks/1/full", "10"))
            self.assertEqual(release.announcement_channel("v1.2.12-test.7"), ("https://discord.com/api/webhooks/2/test", "20"))

    def test_test_release_without_its_channel_is_refused(self):
        env = {"DISCORD_RELEASES_WEBHOOK_URL": "https://discord.com/api/webhooks/1/full", "DISCORD_RELEASES_CHANNEL_ID": "10",
               "DISCORD_TEST_RELEASES_WEBHOOK_URL": "", "DISCORD_TEST_RELEASES_CHANNEL_ID": ""}
        with patch.dict(os.environ, env):
            with self.assertRaisesRegex(ValueError, "DISCORD_TEST_RELEASES_WEBHOOK_URL"):
                release.announcement_channel("v1.2.12-test.7")

    def test_receipt_update_uses_rest_database_id(self):
        published = {"id": "RE_graphql_node", "databaseId": 123, "tagName": "v1.0.0", "body": "Before"}
        with patch.dict(os.environ, {"GH_REPO": "owner/repo"}), patch.object(release, "gh") as command:
            release.set_body(published, "After")
            self.assertIn("repos/owner/repo/releases/123", command.call_args.args)
            self.assertEqual(json.loads(command.call_args.kwargs["data"]), {"tag_name": "v1.0.0", "body": "After"})


if __name__ == "__main__":
    unittest.main()
