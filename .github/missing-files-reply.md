Thanks for the ticket. It has no log or performance files attached. If it is about one of these, please add the files in a comment:

**The game crashes, closes by itself or does not start:** attach `godot.log`.

- Windows: `%APPDATA%\Godot\app_userdata\Engine\logs\godot.log`
- Linux: `~/.local/share/godot/app_userdata/Engine/logs/godot.log`
- Android: `Android/data/org.supermetroid.rebirth/files/Documents/logs/godot.log` on the internal storage, easiest to reach from a computer over USB

If you have started the game again since the crash, attach the older log from the same folder, the one named for the crash's date and time.

**The game is slow or stutters:** run the performance diagnostic and attach its files.

- Windows: start `SuperMetroidRebirthDiagnostic.exe`, in the game's folder. When it is done it opens `diagnostics\<date and time>\send\`. Compress the `diagnostic-<date and time>.tar.zpaq.001` file, and any others there, to a ZIP and attach that.
- Linux: run `./SuperMetroidRebirth.x86_64 --diagnose` in the game's folder, then attach `summary.txt` and `frames.csv` from `diagnostics/<date and time>/`.
- Android (version 2.0.0 or later): install `SuperMetroid-Rebirth-android-diagnostic.apk`, from the same release as your game, beside the game. Open Rebirth Diagnostic, press Start, and when the game has closed press Save report. Attach the `diagnostic-<date and time>.zip` you saved.

If it is about anything else, there is nothing to attach. The full steps are in [Reporting an issue](https://github.com/MrJackSpade/SuperMetroidDecomp/blob/main/docs/reporting-issues/README.md).
