# Custom music (MSU-1 packs)

**English** · [Español](custom-music.es.md)

Any piece of the game's music can be replaced by a track of your own: an **MSU-1 track** (`.pcm`), as MSU-1 music packs
for Super Metroid supply, or a **WAV file** (`.wav`). The game plays your track in place of its own, from a music pack
installed as a mod.

## Installing an MSU-1 pack

An MSU-1 pack made for Super Metroid installs as it is. On the title screen's **MODS** page choose **IMPORT**, and then
either:

- the pack's **zip** (repack a `.7z` or `.rar` as a zip first); or
- **any one track** (`.pcm`) in the pack's unpacked folder, which brings the rest of the folder with it. On Android choose
  the zip: the system gives the game one file alone.

The game reads each track's number from the end of its name (`supermetroid_msu1-11.pcm`, `sm-11.pcm`, `11.pcm`) and plays it
where the original's MSU-1 patch does:

| Track | Piece | Track | Piece |
| --- | --- | --- | --- |
| 1 | Samus's fanfare | 16 | West Maridia |
| 2 | Item fanfare | 17 | Tourian |
| 3 | Item rooms, elevators | 18 | Mother Brain |
| 4 | Title, opening | 19 | Ridley, Draygon, Torizos |
| 5 | Title screen | 20 | Escape |
| 6 | Arriving at Crateria | 21 | A Torizo wakes |
| 7 | Blue Brinstar, on arriving | 22 | Kraid, Phantoon, Crocomire |
| 8 | Lower Crateria | 23 | Before a boss |
| 9 | Tourian's statues | 24 | Spore Spawn, Botwoon |
| 10 | Samus's theme | 25 | Ceres Station |
| 11 | Green Brinstar | 26 | Wrecked Ship, no power |
| 12 | Red Brinstar | 27 | Wrecked Ship, powered |
| 13 | Upper Norfair | 28 | Introduction |
| 14 | Lower Norfair | 29 | Samus's death |
| 15 | East Maridia | 30 | Credits |

A piece whose track the pack leaves out keeps the game's own music.

## Making a music pack

A music pack is a [mod](mods.md): a zip with a `mod.json` at its top and your tracks in its `music` folder, named for the
pieces they replace.

```
my-music.zip
├── mod.json
└── music/
    ├── crateria_arrival.pcm
    ├── item_fanfare.pcm
    └── samus_theme_upper_crateria/
        └── samus_theme.pcm
```

`mod.json` gives the pack's id, name, version and game versions (see [Making mods](modding.md#the-manifest)). Install it
on the title screen's **MODS** page with **IMPORT**, or publish it in a repository's `Mods` folder for **BROWSE**
([Making mods](modding.md#publishing-it-in-a-repository)). It is kept in the game's own data, so updates of the
game leave it as it is; uninstall it and the game's own music plays again.

## Naming

Name each track exactly as the piece it replaces, with its own ending: to replace `crateria_arrival`, give
`music/crateria_arrival.pcm` (or `music/crateria_arrival.wav`).

- A piece may have a `.pcm` or a `.wav`, never both: the game refuses to play a piece with two.
- One version of the Samus theme is in a folder of its own: replace it with
  `music/samus_theme_upper_crateria/samus_theme.pcm`.

### The pieces

- `baby_metroid_theme`
- `blue_brinstar_arrival`
- `boss_room_tension`
- `ceres_explosion`
- `ceres_explosion_with_samus_aboard`
- `ceres_flight`
- `ceres_station`
- `crateria_arrival`
- `crateria_arrival_zebes_awake`
- `credits`
- `east_maridia`
- `elevator`
- `escape`
- `galaxy_at_peace`
- `green_brinstar`
- `introduction`
- `item_fanfare`
- `kraid_and_phantoon_battle`
- `last_metroid_in_captivity`
- `lower_crateria`
- `lower_norfair`
- `mini_boss_battle`
- `mother_brain_battle`
- `red_brinstar`
- `ridley_and_draygon_battle`
- `samus_death`
- `samus_fanfare`
- `samus_theme`
- `samus_theme_upper_crateria/samus_theme`
- `silent_song`
- `statue_hall`
- `title_opening`
- `title_screen`
- `torizo_awakening`
- `tourian`
- `tourian_statues`
- `upper_norfair`
- `west_maridia`
- `wrecked_ship_powered_down`
- `wrecked_ship_powered_up`
- `zebes_explosion`

## Looping

The game decides which pieces loop, as the original does; your file does not.

- **MSU-1 track:** a piece that loops goes back to the loop point in the track's header. A piece played once ignores it.
- **WAV file:** a piece that loops goes back to the file's loop marker, or to its start if it has none.

## Formats

- **`.pcm`:** a standard MSU-1 track: `MSU1`, the loop point as a 32-bit little-endian sample number, then 16-bit
  stereo samples at 44,100 Hz. The loop point must lie before the track's end.
- **`.wav`:** 8- or 16-bit PCM WAV.
