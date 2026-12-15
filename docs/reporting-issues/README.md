# Reporting an issue

Open a ticket on [GitHub Issues](https://github.com/MrJackSpade/SuperMetroidDecomp/issues/new). In every ticket, say:

- the version you played, from the name of the release you downloaded (`v1.5.9`, for example);
- your platform: Windows, Linux or Android, and on Android the device's model;
- what happened, and how to make it happen again.

Then attach the files for your kind of problem, by dragging them into the ticket's text box:

| Problem | Attach |
| --- | --- |
| The game crashes, closes by itself or does not start | [`godot.log`](#crashes-godotlog) |
| The game is slow or stutters | [The performance diagnostic's files](#performance-the-diagnostic) |

Anything attached to a ticket is public.

## Crashes: `godot.log`

| Platform | File |
| --- | --- |
| Windows | `%APPDATA%\Godot\app_userdata\Engine\logs\godot.log` |
| Linux | `~/.local/share/godot/app_userdata/Engine/logs/godot.log` |
| Android (v1.3.5 or later) | `Android/data/org.supermetroid.rebirth/files/Documents/logs/godot.log`, on the internal storage |

- **Windows:** paste the path into File Explorer's address bar to open the file, or leave `godot.log` off the end to
  open its folder.
- **Android:** connect the device to a computer by USB and choose "File transfer". Most file managers on the device
  cannot open `Android/data`. Copy the log before uninstalling the game, which deletes it.
- **Started through RecompLauncher:** the log is `logs/rebirth.log` in the data folder the launcher keeps for the game.

`godot.log` is the last time the game ran. If you have started the game again since the crash, attach the older log from
the same folder instead, named for its date and time: `godot2026-12-15T06.13.07.log`, for example. Only the last few are
kept.

## Performance: the diagnostic

The diagnostic plays the game's demos with your own settings and mods, and times every frame. Leave the computer alone
while it runs. The game closes by itself at the end.

### Windows (v1.5.9 or later)

1. Start `SuperMetroidRebirthDiagnostic.exe`, beside `SuperMetroidRebirth.exe` in the game's folder. It asks for an
   administrator's rights, which Windows needs to record the processor.
2. When it is done, it opens the folder with the files to send:
   `diagnostics\<date and time>\send\`, in the game's folder. They are named
   `diagnostic-<date and time>.tar.zpaq.001`, then `.002` and on if there are more.
3. GitHub does not take `.001` files as they are: select them, right-click, and compress them to a ZIP file. Keep
   `diagnostic-` at the start of its name.
4. Attach the ZIP. GitHub takes files of up to 25 MB; if yours is larger, put two parts in each ZIP.

The recording also names the other programs running on the computer at the time, so close any you would rather not show.

### Linux (v1.5.9 or later)

1. In a terminal, in the game's folder (the AppImage's is `SuperMetroidRebirth`, beside it), run
   `./SuperMetroidRebirth.x86_64 --diagnose`, or `./SuperMetroidRebirth.arm64 --diagnose` on ARM64.
2. Attach both files it writes into `diagnostics/<date and time>/`, in the game's folder: `summary.txt` and `frames.csv`.

### Android

There is no diagnostic for Android yet. Attach [`godot.log`](#crashes-godotlog), and say which device you have, where in
the game it is slow, and whether turning off the lights or the 3D effects helps.
