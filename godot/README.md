# Super Metroid Rebirth: the Godot project

This folder is Rebirth, the game written new in Godot. This README is where its developer documentation is kept. To
play the game rather than work on it, see [Rebirth setup](REBIRTH-SETUP.md).

## Setting up from a fresh clone

The repository holds no part of the game's own pictures, sounds or data. You make them once, from your own ROM, into
`godot/assets`, and the project reads them from there. These steps are for Windows, in PowerShell.

### What you need

- git
- the [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0)
- [Godot 4.7.2, the .NET edition](https://godotengine.org/download/archive/4.7.2-stable/). The standard edition
  cannot open the project, which is written in C#.
- a **Super Metroid Japan/USA NTSC v1.0 ROM** (`.smc` or `.sfc`), unheadered or with a 512-byte copier header. PAL
  images, other revisions and patched ROMs are not supported. The game itself takes a ZIP holding the ROM; the extractor
  run by hand, as here, does not.

### Steps

```powershell
# 1. Get the code. The history is not needed.
git clone --depth 1 https://github.com/MrJackSpade/SuperMetroidDecomp.git
cd SuperMetroidDecomp

# 2. Build the asset extractor.
dotnet build extractor/SuperMetroid.RebirthAssets -c Release

# 3. Make the assets from your ROM into godot/assets.
.\extractor\SuperMetroid.RebirthAssets\bin\Release\net10.0\SuperMetroidRebirthAssets.exe "C:\path\to\Super Metroid.smc" godot\assets

# 4. Build the project's C#.
dotnet build godot\Engine.csproj
```

Then open the project in the Godot editor: import `godot/project.godot` from the Project Manager, or run
`Godot_v4.7.2-stable_mono_win64.exe --path godot -e`. Press F5 to run the game.

Step 3 prints a line of JSON for each step of its progress and ends with exit code 0. Afterwards, `godot/assets` holds
folders such as `rooms`, `samus` and `tiles`, about 15,000 files in all. Exit code 4 means the file is not the
supported ROM.

### What to expect in the editor

- **The FileSystem panel does not list `assets`.** The extractor writes a `.gdignore` into the folder, which has Godot
  leave it alone. The game reads its assets as plain files from `res://assets`, never as imported resources, so Godot
  has no need to import them.
- **Rooms and actors draw in the editor only once the C# is built** (step 4, or the editor's Build button). A room
  scene draws its terrain, and an actor its picture, through the project's own C# code, which the editor runs only
  once it is built. Before that the scenes open empty.
- **The extractor stops if its input is closed.** It ends with exit code 3 when its standard input closes, because
  that is how it knows the game that started it has gone. Run it in an ordinary terminal, with nothing redirected
  into it.

### Running with another assets folder

To try assets kept elsewhere (made from another ROM, or with edited pictures) without copying them over
`godot/assets`, start the game with `--assets=` and the folder:

```powershell
Godot_v4.7.2-stable_mono_win64.exe --path godot -- --assets="C:\path\to\other\assets"
```

From the editor, put `--assets="C:\path\to\other\assets"` in Project Settings, Editor, Run, Main Run Args. An exported
game takes it as it is: `SuperMetroidRebirth.exe --assets="C:\path\to\other\assets"`, and makes nothing into that
folder. The capture scene (`game/tests/fx_shots.tscn`) reads the same folder when given it. A folder that is not there
stops the game at start with an error naming it.

### Making the assets again

The assets are made by the extractor as the checkout has it. After pulling a change to the extractor (anything
under `extractor`, or under `core`, which it is built with), run steps 2 and 3 again.

`godot/assets.ps1` does steps 2 and 3 in one command, from the ROM beside the main checkout (`Super Metroid.smc`),
and stops at once without one. With `-IfStale` it makes them only when the extractor's sources have changed since.

## Where to go next

Start with [the v1.0.0 manifesto](../docs/v1.0.0-manifesto.md), then
[the architecture guide](../docs/godot-architecture.md) and [the type system](../docs/godot-types.md).
