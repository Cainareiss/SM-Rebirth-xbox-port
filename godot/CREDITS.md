# Credits

## Engine

Super Metroid Rebirth is made with the [Godot Engine](https://godotengine.org/license), copyright (c) 2014-present Godot
Engine contributors, copyright (c) 2007-2014 Juan Linietsky, Ariel Manzur, and with
[.NET](https://github.com/dotnet/runtime), copyright (c) .NET Foundation and Contributors. Each is under the MIT licence,
whose text is under Sound below. What Godot itself carries is listed, with its licences, in its
[COPYRIGHT.txt](https://github.com/godotengine/godot/blob/4.7.2-stable/COPYRIGHT.txt).

## Fonts

Super Metroid Rebirth writes its menus' words in these fonts. Each is shipped with every file of its archive, in
`game/fonts/`; the changes made to each are listed in its `changes.txt` (a ">", the accented capitals of the western
languages, and punctuation, brackets and an up arrow where it had none, #4819, #4834).

- "Super Metroid (Large) (SNES)" by Patrick H. Lauke, https://fontstruct.com/fontstructions/show/2384938, licensed under
  a Creative Commons Attribution license (http://creativecommons.org/licenses/by/3.0/). Made with FontStruct.
- "Super Metroid (SNES)" by Patrick H. Lauke, https://fontstruct.com/fontstructions/show/2384941, licensed under a
  Creative Commons Attribution license (http://creativecommons.org/licenses/by/3.0/). Made with FontStruct.

The flags beside each language's name (#4870) are drawn from "Noto Color Emoji" by Google, version 2.051
(https://github.com/googlefonts/noto-emoji), licensed under the SIL Open Font License, Version 1.1 (its `OFL.txt` is in
`game/fonts/noto-color-emoji-flags/`). It is cut to the regional indicator letters and the flags they make, as
`noto-color-emoji-flags.ttf`, and the menus' fonts fall back on it.

The letters the cartridge's letterings lack are drawn, as the assets are made, from these fonts and the two above (#4834).
Each is kept in the repository with its licence in `tools/fonts/collection/`, and the asset extractor carries its
letters as pixels (`extractor/SuperMetroid.AssetExtraction.Rebirth/Styles/`, written by `tools/fonts/write_styles.py`).

- "Super Metroid (Intro) (SNES)" by Patrick H. Lauke, https://fontstruct.com/fontstructions/show/2381702, licensed under
  a Creative Commons Attribution license (http://creativecommons.org/licenses/by/3.0/). Made with FontStruct.
- "Super Metroid (Large Alt) (SNES)" by Patrick H. Lauke, https://fontstruct.com/fontstructions/show/2383815, licensed
  under a Creative Commons Attribution license (http://creativecommons.org/licenses/by/3.0/). Made with FontStruct.
- "Super Metroid (Small) (SNES)" by Patrick H. Lauke, https://fontstruct.com/fontstructions/show/2387216, licensed under
  a Creative Commons Attribution license (http://creativecommons.org/licenses/by/3.0/). Made with FontStruct.
- "Super Metroid (Small Alt) (SNES)" by Patrick H. Lauke, https://fontstruct.com/fontstructions/show/2388658, licensed
  under a Creative Commons Attribution license (http://creativecommons.org/licenses/by/3.0/). Made with FontStruct.

The fonts' archives: https://www.splintered.co.uk/experiments/archives/

## Sprite sheets

Super Metroid Rebirth cuts a Samus sprite sheet the player imports by SpriteSomething's layout, shipped unchanged with
its licence in `game/sprites/spritesomething/`, and colours it by SpriteSomething's rules.

- [SpriteSomething](https://github.com/Artheau/SpriteSomething/) by Artheau & Mike Trethewey, licensed under
  CC BY-SA 4.0 (https://creativecommons.org/licenses/by-sa/4.0/).

## Maps and options

The maps of the explored areas follow [VARIA Randomizer](https://github.com/theonlydude/RandomMetroidSolver)'s, whose map
files the asset extractor carries with their licence (`extractor/SuperMetroid.AssetExtraction/Frontend/Map/Varia/`),
copyright (c) 2022 dude & flo and others, MIT licence. Hard mode and the options marked as VARIA's in the README follow it
too.

The Redux mod (`Mods/redux/`) follows Super Metroid Redux by ShadowOne333.

## Sound

The sounds and music made from the player's ROM are written by OggVorbisEncoder
(https://github.com/SteveLillis/.NET-Ogg-Vorbis-Encoder), a managed port of libvorbis's encoder, copyright (c) 2016 Steve
Lillis, MIT licence, kept with two defects fixed in `extractor/OggVorbisEncoder/`.

Godot, .NET, VARIA's map files and OggVorbisEncoder are each under this licence:

> Permission is hereby granted, free of charge, to any person obtaining a copy of this software and associated
> documentation files (the "Software"), to deal in the Software without restriction, including without limitation the
> rights to use, copy, modify, merge, publish, distribute, sublicense, and/or sell copies of the Software, and to permit
> persons to whom the Software is furnished to do so, subject to the following conditions:
>
> The above copyright notice and this permission notice shall be included in all copies or substantial portions of the
> Software.
>
> THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR IMPLIED, INCLUDING BUT NOT LIMITED TO THE
> WARRANTIES OF MERCHANTABILITY, FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE AUTHORS OR
> COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR
> OTHERWISE, ARISING FROM, OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE SOFTWARE.

## Randomizer

The Randomizer mod (`Mods/randomizer/`) carries the logic its worlds are proven finishable by, `randomizer/logic.json`,
made from:

- "sm-json-data" (https://github.com/vg-json-data/sm-json-data), developed by the A Link to the Past Randomizer & Super
  Metroid Randomizer communities, licensed under CC BY 4.0 (https://creativecommons.org/licenses/by/4.0/). Its rooms,
  strats and requirements are written in this game's names, and the strats this game does not judge are left out.

sm-json-data's rooms were joined to this game's by "Map Rando"'s room geometry and vanilla map
(https://github.com/blkerby/MapRandomizer, MIT licence, by maddo and kyleb), which are not carried. The mod's sets of
techniques (its own and its MEDIUM and HARD options) are Map Rando's Basic, Medium and Hard skill presets, its items are placed by Map Rando's rules, and the shuffle
of doors between areas is VARIA's area randomizer's (https://github.com/theonlydude/RandomMetroidSolver, MIT licence).

The mod's maps (`randomizer/maps.json`) are made by the map maker (`tools/map-maker`) by the rules of Map Rando's map
generator ("map-gen", https://github.com/blkerby/map-gen, by maddo and kyleb) and by its trained model, which chooses each
room; the model and the generator's list of rooms are fetched from its authors and are not in this repository. The escape's timings of
a world of MAP (`randomizer/escape.json`) are Map Rando's (its `escape_timings.json`), written in this game's rooms and
exits, with its escape timer's multipliers of its Basic, Medium and Hard presets.

## Compression

The Windows build's frame-time diagnostic, `SuperMetroidRebirthDiagnostic.exe`, compresses its report with libzpaq
7.15 by Matt Mahoney (https://mattmahoney.net/dc/zpaq.html), which is public domain (the Unlicense), kept unchanged in
`diagnostic/zpaq/`. libzpaq carries within it divsufsort.c for libdivsufsort-lite, under this licence:

> Copyright (c) 2003-2008 Yuta Mori All Rights Reserved.
>
> Permission is hereby granted, free of charge, to any person obtaining a copy of this software and associated
> documentation files (the "Software"), to deal in the Software without restriction, including without limitation the
> rights to use, copy, modify, merge, publish, distribute, sublicense, and/or sell copies of the Software, and to permit
> persons to whom the Software is furnished to do so, subject to the following conditions:
>
> The above copyright notice and this permission notice shall be included in all copies or substantial portions of the
> Software.
>
> THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR IMPLIED, INCLUDING BUT NOT LIMITED TO THE
> WARRANTIES OF MERCHANTABILITY, FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE AUTHORS OR
> COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR
> OTHERWISE, ARISING FROM, OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE SOFTWARE.
