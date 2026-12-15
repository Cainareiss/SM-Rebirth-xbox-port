# RetroArch shader filters

**English** · [Español](retroarch-shaders.es.md)

Rebirth can draw its picture through RetroArch's shader presets: CRT screens, scanlines, handheld LCDs, xBR smoothing
and the rest. The game ships with none. You download them from RetroArch and import the zip as it is: the game makes it
into a [mod](mods.md). Importing a pack's zip as it is needs Rebirth 1.5.4 or later.

## 1. Get the shaders

Download RetroArch's shader packs. These are the same files RetroArch's Online Updater fetches:

- **Slang shaders** (RetroArch's current format; the larger collection):
  [shaders_slang.zip](https://buildbot.libretro.com/assets/frontend/shaders_slang.zip)
- **GLSL shaders** (the older format):
  [shaders_glsl.zip](https://buildbot.libretro.com/assets/frontend/shaders_glsl.zip)

The same shaders are on GitHub, in [libretro/slang-shaders](https://github.com/libretro/slang-shaders) and
[libretro/glsl-shaders](https://github.com/libretro/glsl-shaders). If RetroArch is installed, its `shaders` folder
already holds `shaders_slang` and `shaders_glsl`; a zip of either folder, or of the whole `shaders` folder, works too.

## 2. Import it

On the title screen, choose **MODS**, then **IMPORT**, and choose the zip you downloaded. Don't unzip it. The game
installs the pack as a mod of its own, named for the pack (`shaders_slang`, `shaders_glsl`). It works on every
platform, Android included, and updates of the game leave it as it is.

- Import one pack or both; each is its own mod. With both, a preset that both packs give is listed
  twice, the GLSL one first.
- Importing a pack again, a newer download say, takes the place of the one installed.
- On the mod's page under **INSTALLED**, **ENABLED** switches it on and off. While it is off, its presets are not in the
  menu.
- A filter is only look, so a shader pack stays on with **TAS SYNC** on.

A single shader works too: **IMPORT** a `.slang` or a `.glsl` file by itself. The game installs it as a mod named for
the file, with a preset of one pass that draws it, as RetroArch does with a shader loaded by itself. It is listed by
its name, before the packs' presets. A preset (`.slangp`, `.glslp`) cannot be imported alone, since it needs the shader
files it names: import the zip of its pack.

## 3. Choose a preset

Open **Options → GRAPHICS → FILTER**:

- Every preset the mods give is listed, in order of its folder. Where two presets have the same name, each shows its
  folder's name before it (`crt/crt-geom`). The list shows `NONE` while no mod gives a preset.
- **SEARCH**, at the top, narrows the list as you type to the presets with those letters in their name or their folders'
  names: `crt`, for example. Enter keeps the search; Escape, or cancel on a controller, puts back the one before.
- Choose a preset to draw the picture through it; `ON` shows after its name. Choose it again to turn the filter off.
- `CAN'T USE` shows in place of `ON` when the preset cannot be drawn. The reason is written to the game's log
  (`logs/godot.log`).

Before version 2.0.0 the page has three rows instead: **FOLDER** and **PRESET** choose a preset, `OFF` before a folder's
first preset turning the filter off, and **STATUS** says whether the picture is drawn through it.

The filter covers the whole picture, including the HUD and the menus. The game remembers the choice like any other
option.

## A pack in a mod of your own

To publish a pack in a repository for **BROWSE**, or to put several packs in one mod as options, make the mod yourself
([Making mods](modding.md)): its files lie in its `filters` folder, each pack in a folder of its own with all its
subfolders, since presets find their shaders and pictures by paths relative to themselves.

```
my-shaders/
├── mod.json
└── filters/
    └── shaders_slang/
        ├── crt/
        │   ├── crt-royale.slangp
        │   └── ...
        ├── include/
        └── ...
```

Only a preset itself is looked up through the mods. Its shaders and pictures are read from the mod that gives the
preset, so where two mods give a preset at the same path, the higher mod's is drawn with its own shaders, and a mod
cannot change one shader of another mod's pack.

## Presets tried

These were installed from the packs above and checked in the game on 2026-12-07:

| Pack | Presets |
| --- | --- |
| Slang | `crt/crt-royale`, `crt/crt-guest-advanced`, `crt/zfast-crt`, `edge-smoothing/xbrz/xbrz-freescale`, `ntsc/ntsc-adaptive`, `handheld/lcd-grid-v2` |
| GLSL | `crt/crt-geom`, `crt/crt-easymode`, `xbr/xbr-lv2`, `scanlines/scanline` |

Most of the other presets load too. A few need features Godot's renderer does not have, and those show `CAN'T USE`.
If a preset loads but looks wrong compared with RetroArch, report it on
[GitHub Issues](https://github.com/MrJackSpade/SuperMetroidDecomp/issues) and name the preset's path inside the pack.
