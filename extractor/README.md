# The asset extractor

This directory holds the program that makes Rebirth's assets from the player's own ROM, and what it reads. The game
in `godot/` never references it, but for the Android build, which carries it to make the assets on the device
([the v1.0.0 manifesto](../docs/v1.0.0-manifesto.md), section 1).

It is what is left of the C# port, the game once released as Classic. That game was deleted on the owner's order of
2026-12-08: "Delete the classic project and all of the resources/files/code that only relates to Classic". What
remains of it here is what the extractor reaches; the rest is in the repository's history.

## Projects

`Extractor.slnx` holds them all. Each but the generator is built with the shared core (`core/Rebirth.Core`), the classes
of the files the game reads:

| Project | What it is |
| --- | --- |
| `SuperMetroid.RebirthAssets` | The program (`SuperMetroidRebirthAssets`) shipped beside the game: `SuperMetroidRebirthAssets ROM FOLDER` makes the assets into `FOLDER`. It reports its progress on standard output, a line of JSON each, and stops when its standard input closes (the game that asked for the assets went away). |
| `SuperMetroid.AssetExtraction.Rebirth` | What it writes: every asset format of the Godot engine, from the decoded cartridge (`RebirthAssets.Make`). |
| `SuperMetroid.AssetExtraction` | Reading the cartridge: decompression, levels, pictures, palettes, sounds. |
| `SuperMetroid.Core` | The old game's definitions the extractor reads: rooms, doors, enemies, animations, the tables of the game's behaviour. Some of the room tools in `tools/godot-rooms` read files of it as text. |
| `OggVorbisEncoder` | The Ogg Vorbis encoder the sounds are written with. |
| `SuperMetroid.Generators` | The source generator that gives the extractor its version (`CodeIdentityGenerator`): a hash of the code, so assets made by another extractor are made again. |

## Building and running

Build with `pwsh -File tools/build.ps1` from the repository's root. To make the Godot project's assets from this
checkout's extractor, run `pwsh -File godot/assets.ps1` ([setting up the Godot project](../godot/README.md)).

The extractor needs the Japan/USA v1.0 ROM (SHA-256
`12b77c4bc9c1832cee8881244659065ee1d84c70c3d29e6eaf92e6798cc2ca72`, without a copier header; one with a 512-byte header is
taken too, the header passed over). With another file it stops with exit code 4.

## Test fixtures

`csharp/test-fixtures/` holds the recorded movies' compact traces and most of the movies (two are in
`glitch-demos/converted`), which the Godot movie runs play
(`godot/movie.ps1`, [SMV gameplay parity](../docs/smv-gameplay-parity.md)), and some of the native captures the Godot
glitch checks compare against, the rest of which are in `godot/game/tests/glitches/fixtures`. All are kept in Git LFS.
