> **Port experimental para Xbox Dev Mode (UWP/DirectX 12):** MSIX v0.3.9 foi gerado e assinado com a logo fornecida nos ícones e splash do pacote. O usuário testará diretamente no Xbox; o pacote não foi instalado novamente no PC. O DualSense não respondeu no teste de PC da v0.3.8; v0.3.9 inclui diagnósticos de entrada e ainda aguarda confirmação no Xbox. Build e hashes: [xbox/README.md](xbox/README.md) e [relatório v0.3.9](xbox/reports/rebirth-game-msix-build-v0.3.9.json). ROM, PCK e assets derivados permanecem locais.

[![Join the Discord server — releases, playtesting, and project discussion](docs/images/discord-banner.svg)](https://discord.gg/N2W9pE7qWM)

<p align="center"><strong><a href="https://discord.gg/N2W9pE7qWM">Join the Discord server</a> · <a href="https://github.com/MrJackSpade/SuperMetroidDecomp/releases">Download releases</a></strong></p>

# Super Metroid: Rebirth

Super Metroid written new in Godot, for Windows, Linux and Android. It plays exactly as the cartridge does, from the opening to
the ending, and adds widescreen, dynamic lighting, effects in depth, shader filters and a full options menu.

Nothing of the game itself is shipped: you supply your own ROM, and the game's pictures, sounds and data are made from it
on your machine.

<table>
  <tr>
    <td align="center"><img src="docs/images/rebirth-landing-site.png" alt="Samus standing on her gunship in the rain at the Landing Site"><br><sub>Landing Site</sub></td>
    <td align="center"><img src="docs/images/rebirth-kihunters.png" alt="Samus firing up at Kihunters in Brinstar, her visor lighting the way"><br><sub>Kihunters in Brinstar</sub></td>
  </tr>
  <tr>
    <td align="center"><img src="docs/images/rebirth-grapple-norfair.png" alt="Samus swinging on the Grapple Beam over the lava in Norfair"><br><sub>Grapple Beam in Norfair</sub></td>
    <td align="center"><img src="docs/images/rebirth-below-spazer.png" alt="Samus jumping between spikes in Red Brinstar"><br><sub>Red Brinstar</sub></td>
  </tr>
  <tr>
    <td align="center"><img src="docs/images/rebirth-fireflea.png" alt="Samus in the dark among the Fireflea lights of Green Brinstar"><br><sub>Fireflea in Green Brinstar</sub></td>
    <td align="center"><img src="docs/images/rebirth-flyway.png" alt="Samus spinning through the Mellas of the Flyway"><br><sub>Flyway</sub></td>
  </tr>
  <tr>
    <td align="center"><img src="docs/images/rebirth-wrecked-ship.png" alt="Samus running through the Wrecked Ship's basement"><br><sub>Wrecked Ship</sub></td>
    <td align="center"><img src="docs/images/rebirth-power-bomb.png" alt="A Power Bomb going off at the Landing Site"><br><sub>Power Bomb</sub></td>
  </tr>
  <tr>
    <td align="center"><img src="docs/images/rebirth-equipment.png" alt="The pause screen's equipment page with every item"><br><sub>Equipment</sub></td>
    <td></td>
  </tr>
</table>

The gameplay pictures are from the game's own attract demos, drawn by Rebirth at 1920×1080.

## What the project is for

- **The same game as the cartridge.** Every update matches the cartridge: positions, timings, the order things happen
  in, random draws, damage and drops, from power-on through the title, menus, cinematics, doors and pauses. The test
  is recorded movies of real play, a full 100% run among them, played through the game update by update and checked
  against the cartridge as they go.
- **Designed as a Godot game, not ported.** Rebirth is written new, the way a Godot developer would build the game
  today, with none of the original program's structure carried over.
- **Assets anyone can open.** The assets made from your ROM are plain text, images and sound in neutral formats,
  meant to be read and changed.

What the project is and the principles of its design are in [the manifesto](docs/manifesto.md).

## Features

All optional, except the map tiles.

- Widescreen
- Dynamic lighting and shadows
- 3D effects
- [Mods](docs/mods.md) ([Español](docs/mods.es.md)): music packs, shader filters, sprite sets, languages and physics, installed from the title screen's MODS page
- [Making mods](docs/modding.md) ([Español](docs/modding.es.md)): a guide to making, testing and publishing mods, with options, tags and previews
- Randomizer, as a mod on the MODS page: items, the doors between areas, or a whole new map (from 2.0.0)
- [RetroArch shader filters](docs/retroarch-shaders.md) ([Español](docs/retroarch-shaders.es.md))
- [Custom music (MSU-1 packs)](docs/custom-music.md) ([Español](docs/custom-music.es.md))
- [Samus sprite sets](docs/samus-sprites.md) ([Español](docs/samus-sprites.es.md)): SpriteSomething sheets imported as mods, or sprite sets made by hand
- Hard mode (VARIA)
- Fast doors (VARIA)
- Fast elevators (VARIA)
- No item fanfare (VARIA)
- Respin (VARIA)
- Speedkeep (VARIA)
- Infinite Space Jump (VARIA)
- Map tiles (VARIA)
- Super Metroid Redux's physics, Heavy Physics and weapon cooldowns, as a mod on the MODS page, each an option of it
- [Classic, GBA and Modern controls](#control-styles)
- Languages: English, Japanese and Brazilian Portuguese, with Spanish and French from 2.0.0; mods can add more
- Saved games imported from a cartridge's or an emulator's `.srm` or `.sav` file (from 2.0.0)
- Auto run
- Charge saw: the charge at the arm cannon strikes what it touches
- Clear time to the second

## Control styles

- **Classic:** the original controls. Item select cycles through Missiles, Super Missiles, Power Bombs, Grapple and
  X-Ray; each item can also have a button of its own that selects it.
- **GBA:** Classic, except the selected item is only readied while ARM is held, as in Zero Mission and Fusion.
- **Modern:** no item select. Each item has its own button that uses it at once.

A controller that reports its buttons wrongly (L read as R, A and B swapped) can be given a
[custom controller layout](docs/custom-controller-layout.md) (Windows).

## Downloads

Each [release](https://github.com/MrJackSpade/SuperMetroidDecomp/releases) carries:

| File | What it is |
| --- | --- |
| `SuperMetroid-Rebirth-windows-x64.zip` | Windows |
| `SuperMetroid-Rebirth-linux-x86_64.AppImage` | Linux (x86_64), one file to run |
| `SuperMetroid-Rebirth-linux-x86_64.tar.gz` | Linux (x86_64), an archive |
| `SuperMetroid-Rebirth-linux-arm64.AppImage` | Linux (ARM64), one file to run |
| `SuperMetroid-Rebirth-linux-arm64.tar.gz` | Linux (ARM64), an archive |
| `SuperMetroid-Rebirth-android-arm64.apk` | Android (ARM64), signed |
| `SuperMetroid-Rebirth-android-diagnostic.apk` | Android, the [performance diagnostic](docs/reporting-issues/README.md#performance-the-diagnostic), for reporting slowness |

Releases named `-unstable.N` are test builds for playtesting.

## How to set up and play

You need your own **Super Metroid Japan/USA NTSC v1.0 ROM** (`.smc` or `.sfc`), unheadered or with a 512-byte copier
header, or a ZIP that holds that one ROM. PAL images, other revisions and patched ROMs are not supported.

### Windows

1. Unpack the ZIP into a folder of its own.
2. Start `SuperMetroidRebirth.exe`. The first time, choose your ROM.
3. Wait while the game makes its assets from the ROM; a bar shows the progress. The game then begins.

Keep `SuperMetroidRebirthAssets.exe`, which makes the assets, beside the game.

### Linux

1. Put the AppImage in a folder you can write to, let it run (`chmod +x`, or its properties in your file manager) and
   start it. It makes a folder `SuperMetroidRebirth` beside itself, which holds the game and your saves.
2. The first time, choose your ROM.
3. Wait while the game makes its assets from the ROM; a bar shows the progress. The game then begins.

Or unpack the archive instead (`tar -xzf SuperMetroid-Rebirth-linux-x86_64.tar.gz`), and start
`SuperMetroidRebirth.x86_64`. Keep `SuperMetroidRebirthAssets`, which makes the assets, beside it. On an ARM64 computer
take the files named `arm64`.

### Android

1. Copy your ROM to the device, `Download` for example.
2. Install the APK and start the game. Choose the ROM in the file chooser that opens.
3. Wait while the game makes its assets on the device. The game then begins.

More detail, and what happens after an update, is in [Rebirth setup](godot/REBIRTH-SETUP.md).

## Help and bug reports

For help, release announcements and playtesting, [join Discord](https://discord.gg/N2W9pE7qWM). Report bugs through
[GitHub Issues](https://github.com/MrJackSpade/SuperMetroidDecomp/issues) with the version you
played, your platform, and how to make the problem happen. For a crash or a slow game, attach the files that
[Reporting an issue](docs/reporting-issues/README.md) says how to find.

## Development

- [Setting up the Godot project](godot/README.md): from a fresh clone to the game running in the Godot editor.
- Rebirth lives in [`godot/`](godot/). Start with [the manifesto](docs/manifesto.md),
  [the architecture guide](docs/godot-architecture.md) and [the type system](docs/godot-types.md).
- The asset extractor, which makes the game's assets from the ROM, lives in [`extractor/`](extractor/).
- The test fixtures (`glitch-demos/`, `csharp/test-fixtures/`, the Godot glitch fixtures) are kept in Git LFS, and a
  clone leaves them out. To run the checks, fetch them: `git config lfs.fetchexclude ""` then `git lfs pull`.
- [Tagged releases and Discord announcements](docs/releases.md).

The cartridge's behaviour is cross-checked against:

- [InsaneFirebat's annotated disassembly](https://github.com/InsaneFirebat/sm_disassembly)
- [snesrev's native C reconstruction](https://github.com/snesrev/sm)
- [Patrick Johnston's bank reference](https://patrickjohnston.org/bank/index.html)

## Credits

Rebirth's menus are written in Patrick H. Lauke's FontStruct fonts "Super Metroid (Large) (SNES)" and
"Super Metroid (SNES)", licensed under a [Creative Commons Attribution license](http://creativecommons.org/licenses/by/3.0/).
The languages' flags are Google's [Noto Color Emoji](https://github.com/googlefonts/noto-emoji), licensed under the
SIL Open Font License 1.1. See [godot/CREDITS.md](godot/CREDITS.md).

Rebirth's hard mode, quality-of-life options and maps follow [VARIA Randomizer](https://github.com/theonlydude/RandomMetroidSolver)'s;
its Redux mod follows Super Metroid Redux.
