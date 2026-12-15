# Super Metroid Rebirth: setting it up

Rebirth is the game written new in Godot. It ships with nothing of the game's own: no ROM, no
pictures, no sound. Its assets are made on your computer from your own ROM, once.

## Windows

1. Unpack the ZIP into a folder of its own.
2. Start `SuperMetroidRebirth.exe`. The first time, a window opens for you to choose your ROM.
3. Wait while the assets are made. A bar shows how far the making has come. Leave the game open until it is done:
   if it is closed part-way, nothing half-made is kept, and the making starts again the next time.
4. The game begins.

The game makes its assets with `SuperMetroidRebirthAssets.exe`, which came beside it; keep the two together. Your
ROM is read and never changed. The game keeps a copy of it beside its assets, in the game's folder, so that a new
version unpacked over this one can make its assets again without asking.

If the game runs slowly, start `SuperMetroidRebirthDiagnostic.exe`, beside it. It asks for an administrator's rights,
to record what the computer's processor does while the game plays. The game then plays every one of its demos with your
settings and mods, taking no keys or buttons, says on its screen what it is doing, and closes by itself once it has
packed its report, opening the folder of parts to send: send every file in it with your report.

## Linux

A build for x86_64 and one for ARM64, whatever the distribution; the names below are the x86_64 one's. Each comes as an
AppImage and as an archive.

**The AppImage:** put it in a folder you can write to, let it run (`chmod +x SuperMetroid-Rebirth-linux-x86_64.AppImage`,
or its properties in your file manager), and start it. It lays the game out in a folder `SuperMetroidRebirth` beside
itself, which then holds the game, its assets, your saves and your options, and runs it from there; go on from step 2
below. Put a newer AppImage in its place, and it updates the game in that folder and leaves the rest. Move the two
together.

**The archive:**

1. Unpack the archive into a folder of its own, one you can write to: `tar -xzf SuperMetroid-Rebirth-linux-x86_64.tar.gz`.
2. Start `SuperMetroidRebirth.x86_64`. The first time, your desktop's file chooser opens for you to choose your ROM.
3. Wait while the assets are made. A bar shows how far the making has come. Leave the game open until it is done:
   if it is closed part-way, nothing half-made is kept, and the making starts again the next time.
4. The game begins.

The game makes its assets with `SuperMetroidRebirthAssets`, which came beside it; keep the two together. The file
chooser is the desktop's own, through `xdg-desktop-portal`, which desktop Linux systems carry. Your ROM is read and
never changed; the game keeps a copy of it beside its assets, in the game's folder, as on Windows.

## Android

The game makes its own assets on the device, the first time it starts.

1. Copy your ROM to the device, anywhere its file chooser can reach: `Download`, say.
2. Install the APK and start the game. The device's file chooser opens: choose the ROM. (Leave it without one, and
   any button or a touch of the screen opens it again.)
3. Wait while the assets are made. A bar shows how far the making has come, with the step under way and a count
   that moves with the work. Leave the game open until it is done: if it is closed part-way, nothing half-made is
   kept, and the making starts again the next time.
4. The game begins.

Your ROM is read and never changed. The game keeps a copy of it in its own folder on the device, beside its
assets (`Android/data/org.supermetroid.rebirth/files/Documents`), so that a new version can make its assets again
without asking. Both go with the game when it is uninstalled.

## Moving the game

The game keeps its saves, its options, its controls and its mods in its own folder, beside its assets: `saves`,
`options.json` and `mods`. Move or copy the folder to another place or another computer, and they go with it. (Only
the logs, the compiled shaders and any input recordings stay behind.) Started by RecompLauncher, the game keeps them in
the folder the launcher has for it instead.

## After an update

A new version may read assets the old one did not write.

- **Windows and Linux:** unpacked over the old version, or its AppImage put in the old one's place, it makes them again
  from the ROM it kept, the first time it starts.
  Unpacked into a new folder, it asks for the ROM again.
- **Android:** nothing to do. A new version sees that the assets were made by another, and makes them again from
  the ROM it kept, the first time it starts. To have it ask for a ROM again, clear the game's storage in the
  device's settings.
