# The asset files

Everything of Super Metroid's the game shows, plays or reads as a number is an asset: a plain file under `assets/`,
written from the player's ROM by the asset extractor and never committed. `ContentLibrary` loads them by their path
in that tree. This says what kinds of file there are and where each kind's exact shape is written down. The files
the project names, one by one, are listed in [asset-manifest.md](asset-manifest.md), which
`tools/godot-rooms/asset_manifest.py` writes from the project's scenes and scripts.

## Kinds of file

Each kind is read by one type, and that type's remarks give its exact shape with an example. A data file is JSON
with comments allowed.

| Kind | Where | Read by | What it holds |
| --- | --- | --- | --- |
| A thing's data | `enemies/`, `bosses/`, `objects/`, `samus/` | The values class of the thing that names it, in `core/Rebirth.Core` (`GunshipValues`, `EnemyValues`) | The thing's values by name (each property of the class), its `colliders` by the names of its collider nodes (`EntityNode`), its `timelines` (`TimelineSet`), its `shots` and whatever its own remarks list. |
| A timeline | wherever it is named | `FrameTimeline` | Steps, each with a picture, how long it shows and the cues it gives. |
| A shot | wherever it is named | `ShotType`, `ProjectileSettings` | What a projectile is: its hit, how it moves, how it meets terrain and targets, how it looks. |
| A room layout | `rooms/<area>/` | `TerrainLayout` | The room's tiles, its blocks, its animated tiles and its named patches. |
| A block type | `blocks/` | `BlockType` | The rules of one kind of reactive block. |
| An item type | `items/` | `ItemType` | What an item grants, its message and how it looks. |
| A liquid type | `liquids/` | `LiquidType` | How a liquid slows, what it takes and how it looks. |
| An overlay's look | `effects/` | `OverlayEffect` | The pictures laid over the whole view, how they move and how they are laid over the room. |
| A colour effect's steps | `colours/{graphics}/` | `ColourEffect` | The steps of a change of colours: how long each lasts, the colours it shows changed, listed place by place (a picture's path or a folder of pictures), each as that place's pictures have it and as it is shown, a colour changed in only one region of the pictures with the region's number after a stroke; and a sound it may ask for; and the step it goes back to after its last. One file for each set of graphics the effect is shown in, since a step names colours as that set's pictures have them. |
| The front part of a tile's picture | named beside the picture, as it is with `.front.png` in place of `.png` | `ContentLibrary.LoadFrontOf`, drawn by `Terrain` | The part of a picture of a room's tiles that lies in front of the things standing in the room, the size of the picture and clear elsewhere. The picture itself stays whole; the part is drawn again over the room's things. It may have a map of regions of its own. |
| A picture's map of regions | named beside the picture, as it is with `.regions.png` in place of `.png` | `ContentLibrary.LoadTexture`, read by `Recolouring` | Greys, the size of the picture: each pixel as far from white as the number of the region the picture's pixel there lies in, so the first region is white. A picture has one where a change of colours has to tell apart two parts of it that have one colour. |
| A speed curve | wherever it is named | `SpeedCurve` | The marks of a curve of speeds. |
| Drops and pickups | wherever they are named | `DropTable`, `PickupType` | What an enemy leaves and what each pickup gives. |
| An area | `areas/`, and wherever a screen with a map of its own names | `Area` | An area's name and map: its cells, its markers and the labels laid over it. One area may have a file for each screen that draws it in colours of its own. |
| The game's words | the languages folder the game definition names (`languages/`), one file for each language and nothing else: the languages the game offers are the files there (#4834) | `GameText` | Every message and label by name; under `language` the language's own name, and under `cartridge_language` which of the cartridge's languages, `english` or `japanese`, it is built on; under `locale` its locale as Godot names one (`en`, `pt_BR`), and under names beginning `assets_` the words of the setup that has the assets made, which the extractor also gives by themselves, in every language, before there are assets (`--setup-words`). The extractor writes the cartridge's two and each translation it carries (`extractor/SuperMetroid.AssetExtraction.Rebirth/Languages/`), each with exactly the English's names. |
| A demo | wherever it is named | `DemoRecording` | Recorded input. |
| A backdrop's bands | wherever a `BandedBackdrop` names it | `BandedBackdrop` | The bands of rows a backdrop's picture drifts sideways in: each band's first row and how far it drifts an update, and the row the last ends at. |
| How messages are shown | the file the game definition names | `MessageBoxStyle` | The pictures' folder, the line the window opens about, its size and step, the waits before and after, when a question looks at the player's presses, and, in `written`, the lettering of a message the game writes (`MessageLettering`): its fonts, box cell, width and edge, and the glyph of each control and icon of each message. |
| A font | wherever it is named | `PixelFont` | A picture of a font's characters, each one cell, and the list of them. The extractor completes every lettering of letters with every capital, the stops its style draws, the inverted ¡ and ¿ of its ! and ?, and the accented capitals of the western languages, and every lettering of figures with every figure, in the lettering's own colours (`LetteringCompletion`, #4834). A lettering no style of the collection matches has its letters in the colour that, moved a pixel some ways, best makes the rest, its outline or shadow (#4902). Words placed on a screen name their lettering and say whether the cartridge laid them in the middle of what they are written on (`centred`). |
| A picture | named anywhere; stored in `pictures/` by its id | `ContentLibrary.LoadTexture` | A PNG, at the size it is drawn. A picture's path is its name: each picture is stored once with every flip and rotation of it, the way round most of its names show it, in `pictures/<first two digits of its id>/<id>.png`, its id the first 16 hexadecimal digits of the least SHA-256 of its eight turns (of whether it is in greys or colours, its size and its pixels, turned), and every name showing it, or a flip or rotation of it, is listed with that id in the list of the pictures' names. Its maps (front part, regions, emission, glows) are pictures too, named beside it. |
| The pictures' names | `pictures.json`, at the root | `PictureNames`, read whole as a library is made | `{ "pictures": { name: { "id": id, "turn": turn, "size": [width, height] } } }`: every name a picture is asked for by, with the id of the file that holds it, its size in the game's pixels, and the turn that makes what it shows from the file (`PictureTurn`), a number of three flags done in this order: 4 its rows and columns swapped, 2 flipped top for bottom, 1 flipped left for right (0 as it is; 5 a quarter clockwise, 6 a quarter anticlockwise, 3 half round), numbered by how many names use each, the most used the lowest. A picture is stored the way round most of its names show it, so a picture that is no flip or rotation of another's is stored as it is drawn. Names that show the same pixels the same way round load one texture. A picture, and every map beside it, is drawn at its name's size whatever size its file is (#4759), so a file redrawn at a higher resolution, in place or by a replacement, shows its finer detail at the game's size; what reads a picture's pixels in code reads the file as it is. |
| Sounds and music | the sound and music folders the game definition names | the audio player | One Ogg Vorbis file for each name the game asks for; a name may lead into a folder of the sounds, as this game's do for a sound a set of music plays differently. One that goes on and on says in a comment of the file, `LOOPSTART`, the frame it loops from, counted from its start, and goes on until something else is asked for on its channel: Godot's player plays it to its end and goes back to that frame, frame for frame (`ContentLibrary.LoadSound`, `OggVorbisHeaders`). The file holds exactly the sound's frames, in one channel where the sound's left and right are the same in every frame (Godot plays it on both sides) and in two where they are not. The extractor encodes them at libvorbis's quality 0.8 (#4081). A sound of several layers has its first layer in its own file and the rest beside it numbered before its ending (`name.1.ogg`); one that shares layers with another sound is instead a list of its layers' files, `name.layers.json` (`{ "layers": [paths in the tree] }`), with no file of its own, so each layer is written once however many sounds play it: a set's version of a sound lists the layers the set plays as the shared sound does, and has its own files only for those it plays differently. Whether a piece of music loops is never its file's to say, as players put their own files in its place: the game goes by `audio/music_loops.json` (`{ "pieces": { name: true where the cartridge loops it } }`, #4781). A piece that loops goes back from its end to the frame its `LOOPSTART` gives, or to its start where it gives none; one played once is played once whatever its file gives (`ContentLibrary.LoadMusic`). A player's own music may also be an MSU-1 track (`.pcm`: "MSU1", the frame it loops from as a 32-bit little-endian number, then 16-bit stereo frames at 44100 a second) at the piece's path and named as it is, `name.pcm`, given by a music pack installed as a mod (#4860); the extractor writes none. A WAV file so, `name.wav`, is played the same way; a piece has one or the other, never both. Either is played in place of the piece's Ogg file. Where the piece loops, an MSU-1 track goes back to the frame its header gives, which must be before its end, and a WAV file to its loop marker (its `smpl` chunk, as Godot's loader reads it), or to its start where it has none; where the piece is played once, neither's loop is read, and packs often give a one-shot track a frame past its end (`Msu1Track`, #4780). |

## Sounds

A sound is named for the old game's sound it is: the library it is in ("samus_", "enemy_" or "room_") and its name
there, in lower case with underscores. A piece of music is named for the old track. A sound that
goes on and on is stopped by asking for a stop, which is asked for as a sound is and waits its turn as one: a library's
own (`samus_stop`, `enemy_stop`, `room_stop`), or one for a single sound of it (`samus_stop_spin_jump`). `tools/godot-rooms/check_audio.py` lists any name the project asks for that is none
of these, and `check_words.py` does the same for the game's words.

## Room layouts

A room's scene never holds its tiles. Each version of a room names a layout,
`rooms/<area>/<level>_in_<graphics set>.json`, and the layout is the old room level of that name as that area's rooms
use it, drawn with that set of graphics; a level several areas use, or one drawn with two sets, is written once for
each. Beyond the tiles themselves, a layout answers for these things the old code did with objects placed over the
level:

- **Doors.** The blocks of a door are empty: a room exit's region lies over them. A door's cap is a barrier placed
  in the scene, which draws itself shut, opening and open; so the four blocks of the level a cap stands on are
  empty too, and the layout draws nothing there.
- **Elevators.** The blocks an elevator's platform rests on are solid: the door blocks the old level marks under a
  platform that leads nowhere, and the blocks of the old elevator-platform object.
- **Hidden items.** Where the old code hides an item in a shot block, the layout has that block.
- **Patches.** Every change the old code made to a room's blocks during play is a patch of the layout, by the name
  the manifest lists for it: a bridge collapsing, a wall coming down, the way the animals leave by.
- **Backgrounds.** A background picture is coloured by its room's set of graphics, so it is kept once for each set
  that shows it, as `backdrops/{graphics}/<name>.png`. A room whose old background is part of its level is drawn by its layout. One with a background
  picture of its own has a backdrop in its scene, and the picture is an asset.
- **Drips.** The blocks the old level draws as nothing but drips hanging from a ceiling are drawn with nothing, and
  beside the layout lies `<layout>.drips.json`, `{ "drips": [[x, y], ...], "blocks": [[x, y, picture], ...] }`: where each
  drip those blocks drew hangs, in the room's pixels: its tip's column, at the block's top edge, the ceiling's tile edge;
  and each of those blocks, its top left corner in the room's pixels and its picture. The room's dripping water
  (`DrippingWater`) lets water drip from each drip (#4389), and with the effects in depth switched off draws the blocks
  in their place (#4641).

## Pictures for a set of graphics

A layout names the set of graphics it is drawn with, under "graphics". The old game draws some things into a room
with the room's own blocks: a door's cap, a gate, a station. Such a thing looks as the room's graphics draw those
blocks, so its pictures are written once for each set, in a folder named for the set, and its data names them all by
one path with `{graphics}` where the folder's name goes. A room reads its files through a `ContentLibrary` made for
its set, which puts the set's name there.

## Where a placed thing stands

The room scenes place each of the old code's enemies where the old code placed it. Each of its room objects, which
the old code placed on a block, stands on that block's top-left corner, and its data's colliders and pictures are
measured from there; an item stands on the middle of its block.

## The pictures' tags

Beside the assets folder, not in it, the extractor writes `pictures.tags.json` (#4755), which the game never reads, so
the tree the game reads whole as it starts (`AssetTree`, #4883) does not hold it: it is for a tool to edit pictures by, and tells, of each stored file, every name that shows it and what an edit of it must keep.
`{ "files": { id: { "names": [ ... ] } } }`, by the id the names give (`pictures.json`), each name:

| Tag | What it is |
| --- | --- |
| `name` | The name, the path the game asks for the picture by. |
| `size` | `[width, height]`, the size the game draws it at, in its pixels. |
| `turn` | How the name shows the stored file: `flip_x`, `flip_y` and `swap_axes`, in that order; none for the file as it is. An edit of the file changes every name of it. |
| `category`, `owner` | Whose picture it is: its name's first folder (`samus`, `enemies`, `bosses`, `tiles`, `backdrops`, `menus`, ...), and its folder whole. |
| `source` | Where it comes from: `{ "family", "sheet", "frame", "shades" }`, the frame of a sheet of the cartridge's graphics it is cut from, in the shades its colours are shown in (none for the sheet's own); or `{ "made" }`, how the extractor made it, laid from others, turned, recoloured or drawn, so that an edit of it is not one of the cartridge's graphics. |
| `kind` | `picture`, a picture drawn; `map`, one that goes with a picture, beside it or over a layout (its front part, what of it gives off light, what glows, ...); or `regions`, a picture's map of regions. |
| `map`, `of` | For a map, which it is (`front`, `emission`, `glow`, `regions`, ...), and the picture it lies beside, `null` for one over a layout. |
| `maps` | For a picture, its maps by which, which an edit of it keeps in step. |
| `drawn_by` | Each place a data file names it: `data`, the file; `at`, the names and numbers within it that lead to the name (a timeline's `steps/2/picture` is its third step); and `offset`, `[x, y]`, the offset it is drawn at there, where one is given: where its anchor lies, which an edit keeps for it to line up. |

## Mods

A mod (#4860) is a folder of files that lie at the paths the assets tree's do, with its manifest, `mod.json`, at its
top: `{ "id", "name", "version", "author", "description", "game_versions", "source", "options", "tags", "previews" }`
(`ModManifestData`), the last three optional: `options` are the parts of it switched on their own,
`{ "id", "name", "description", "on" }` each (`ModOptionData`), whose files lie in the mod's `options/<id>/`; `tags` the
words it is found by; `previews` the paths in it of its preview pictures. The id is
lower-case letters, figures, `-` and `_`, beginning with a letter or figure; a name and a version are given; the
description is optional; `game_versions` is the range of game versions it is made for, as NuGet writes one; `source`,
where given, is the GitHub repository, `owner/repository`, whose `Mods` folder holds it. A mod imported is a zip of that
folder, its manifest at the top of the zip or of its one folder. A GitHub repository holds its mods in a folder `Mods`
at its top: its version manifest, `Mods/mods.json`, is `{ "mods": { id: { "name", "author", "description", "versions":
{ version: range }, "options", "tags", "previews" } } }` (`ModRepositoryData`), and a version's files are in `Mods/<id>/<version>/`, with no manifest of
their own: installing one writes its manifest from the version manifest, its source the repository. A mod installed lies
in a folder named for its id in the player's `mods` folder, and `installed.json` beside them lists them in the player's
order, with the repositories the player added: `{ "mods": [ { "id", "on", "options": { id: on } } ], "sources": [ "owner/repository" ] }`
(`InstalledModsData`). The folders of the mods switched on are laid over the tree
(`ContentLibrary.LayOver`): a file is read from the first that holds it, and a data file key by key through every object,
the first to give a key giving its value, a key given as `null` null, and a key none gives the tree's (`JsonLayers`).
