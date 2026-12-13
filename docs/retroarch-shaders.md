# RetroArch shader filters

**English** · [Español](retroarch-shaders.es.md)

Rebirth can draw its picture through RetroArch's shader presets: CRT screens, scanlines, handheld LCDs, xBR smoothing
and the rest. The game ships with none. You get them from RetroArch and install them as a [mod](mods.md). This guide
is for Rebirth 1.5.0 and later.

## 1. Get the shaders

Download RetroArch's shader packs. These are the same files RetroArch's Online Updater fetches:

- **Slang shaders** (RetroArch's current format; the larger collection):
  [shaders_slang.zip](https://buildbot.libretro.com/assets/frontend/shaders_slang.zip)
- **GLSL shaders** (the older format):
  [shaders_glsl.zip](https://buildbot.libretro.com/assets/frontend/shaders_glsl.zip)

The same shaders are on GitHub, in [libretro/slang-shaders](https://github.com/libretro/slang-shaders) and
[libretro/glsl-shaders](https://github.com/libretro/glsl-shaders). If RetroArch is installed, its `shaders` folder
already holds `shaders_slang` and `shaders_glsl`, and you can copy those instead.

## 2. Make the pack a mod

A shader pack is a [mod](mods.md) whose files lie in its `filters` folder. Unzip each pack into a folder of its own
there, keeping all its subfolders. Presets find their shaders and pictures by paths relative to themselves, so a preset
moved out of its pack will not load:

```
my-shaders/
├── mod.json
└── filters/
    ├── shaders_slang/
    │   ├── crt/
    │   │   ├── crt-royale.slangp
    │   │   └── ...
    │   ├── handheld/
    │   ├── include/
    │   └── ...
    └── shaders_glsl/
        ├── crt/
        └── ...
```

Beside `filters`, write the mod's manifest, `mod.json`:

```json
{
  "id": "retroarch-shaders",
  "name": "RetroArch Shaders",
  "version": "1.0.0",
  "description": "RetroArch's slang and GLSL shader packs, as filters.",
  "game_versions": "1.5.0",
  "tags": ["filters", "shaders"]
}
```

`id`, `name`, `version` and `game_versions` are required; the rest is not. `"1.5.0"` installs on 1.5.0 and every later
version. The keys are described in [Making mods](modding.md#the-manifest).

You can install one pack or both, in one mod or in two. With both, folders with the same name (`crt`, for example)
appear twice in the menu, the GLSL one first. Two mods must not hold a pack at the same path: where they do, each file
is read from the higher mod, and the packs mix.

### Each pack as an option

To switch the packs on and off apart in one mod, make each an [option](modding.md#options). Its files go in the mod's
`options/<id>/` folder, laid out as the mod's own:

```
my-shaders/
├── mod.json
└── options/
    ├── slang/
    │   └── filters/
    │       └── shaders_slang/
    │           └── ...
    └── glsl/
        └── filters/
            └── shaders_glsl/
                └── ...
```

```json
"options": [
  { "id": "slang", "name": "Slang", "description": "RetroArch's slang shaders.", "on": true },
  { "id": "glsl", "name": "GLSL", "description": "RetroArch's GLSL shaders.", "on": true }
]
```

Each option the manifest lists needs its folder, and `options/` holds nothing else.

## 3. Install it

Zip the mod's folder, with `mod.json` at the top of the zip or at the top of its one folder. On the title screen,
choose **MODS**, then **IMPORT**, and choose the zip. It works on every platform, Android included, and updates of the
game leave it as it is. To share it, publish it in a repository's `Mods` folder for **BROWSE**
([Making mods](modding.md#publishing-it-in-a-repository)).

On the mod's page under **INSTALLED**, **ENABLED** switches the whole mod on and off, and each option its own pack.
While the mod or the option is off, its presets are not in the menu.

A filter is only look, so a shader mod stays on with **TAS SYNC** on, and its details do not say CHANGES PLAY.

## 4. Choose a preset

Open **Options → GRAPHICS → FILTER**:

- **FOLDER** steps through every folder that holds presets, shown by its own name (`CRT`, `HANDHELD`, ...). `FILTERS`,
  the filters folder itself, comes first, for presets placed directly in it. It shows `NONE` while no mod gives a
  preset.
- **PRESET** steps through that folder's presets. `OFF` comes before the first and turns the filter off.
- **STATUS** shows `ON` when the picture is drawn through the preset, `OFF` with none, and `CAN'T USE` when the preset
  cannot be drawn, or when the mod that gave it is switched off or uninstalled. The reason is written to the game's log
  (`logs/godot.log`).

The filter covers the whole picture, including the HUD and the menus. The game remembers the choice like any other
option.

## Presets tried

These were installed from the packs above and checked in the game on 2026-12-07:

| Pack | Presets |
| --- | --- |
| Slang | `crt/crt-royale`, `crt/crt-guest-advanced`, `crt/zfast-crt`, `edge-smoothing/xbrz/xbrz-freescale`, `ntsc/ntsc-adaptive`, `handheld/lcd-grid-v2` |
| GLSL | `crt/crt-geom`, `crt/crt-easymode`, `xbr/xbr-lv2`, `scanlines/scanline` |

Most of the other presets load too. A few need features Godot's renderer does not have, and those show `CAN'T USE`.
If a preset loads but looks wrong compared with RetroArch, report it on
[GitHub Issues](https://github.com/MrJackSpade/SuperMetroidDecomp/issues) and name the preset's path inside the pack.
