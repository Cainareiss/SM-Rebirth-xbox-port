# Making mods

**English** · [Español](modding.es.md)

A mod is a folder of files that the game lays over its own assets. It can change the game's pictures, music, sounds,
words and filters, and the values its play is made of. This guide is for making and publishing mods. For finding,
installing and switching them, see [Mods](mods.md).

## Start from the game's assets

The game's assets are every file it reads. They are made from your ROM the first time the game starts, and kept in a
folder named `assets`: beside the game's executable on Windows and Linux, and in the game's own folder of the device's
storage on Android. They are plain JSON, PNG and OGG, made to be read and changed.

A mod gives files at the same paths as the assets. To find what to change, find the file in `assets` that holds it.
The formats of the data files are described in [the asset formats](../godot/engine/content/asset-formats.md).

## How a mod's files are laid over the game's

- **A file** (a picture, a sound, a piece of music) is read whole from the first mod that has it.
- **A data file** (`.json`) is read value by value. Give only the values you change: each value comes from the first
  mod whose copy of the file gives it, and a value no mod gives comes from the game's own. An object is laid key by key
  however deep it lies, so a mod changes one value inside it and leaves the rest.
- **A list** (`[...]`) is taken whole from the first mod that gives it. Where a file names its things, as
  `samus/samus.json` names its `mediums` and a weapon names its `variants`, they are an object, so a mod changes one
  by its name.
- **`null`** is a value: a mod that gives `null` for a key gives `null`, and the mods below it and the game's own are
  not asked for it.

To change how high Samus jumps in water, for one, a mod's `samus/samus.json` gives just that value:

```json
{ "mediums": { "water": { "jump_speed": 5.5 } } }
```

A mod higher on the player's INSTALLED list wins over the mods below it.

### Pictures

The game asks for a picture by its name, a path such as `samus/body/running_aim_diagonal_down_left_pose_run_0.png`. The
assets store each picture once, in `pictures/<xx>/<id>.png`, and `pictures.json` lists every name with the id of the
file that shows it, how it is turned from it (`turn`: 1 flipped left for right, 2 upside down, 4 its axes swapped), and
its size in the game's pixels. A mod changes pictures either way:

- **By name:** a PNG at a picture's name path is shown for that name, as it is.
- **By what it shows:** a mod's `pictures.json` gives the names it changes, laid over the game's as any data file's
  values are, and the stored files it names, at `pictures/<xx>/<id>.png` in the mod. A name the mod gives a new `id`
  shows the mod's file, turned as its `turn` says. One drawing then serves every name that shows it, its mirror images
  and turns among them.

## A mod's folder

```
my-mod/
├── mod.json
├── samus/
│   └── samus.json
├── previews/
│   ├── 1.png
│   └── 2.png
└── options/
    └── floaty/
        └── samus/
            └── samus.json
```

- `mod.json`: the mod's manifest, below. A mod published in a repository has none of its own: the repository's
  `mods.json` describes it.
- Everything else lies at an asset's path, but for the previews, which lie wherever the manifest names them, and
  `options/`, which holds each option's files.

## The manifest

```json
{
  "id": "my-mod",
  "name": "My Mod",
  "version": "1.0.0",
  "author": "Me",
  "description": "Samus jumps higher in water, and floats as on the moon if you want.",
  "game_versions": "[1.5.0, 1.6.0)",
  "source": "me/my-mods",
  "tags": ["physics", "water"],
  "previews": ["previews/1.png", "previews/2.png"],
  "options": [
    { "id": "floaty", "name": "Floaty", "description": "Samus falls slower.", "on": false }
  ]
}
```

| Key | | What it is |
| --- | --- | --- |
| `id` | required | What the mod is known by: lower-case letters, figures, `-` and `_`, beginning with a letter or figure. A mod installed under an id already installed takes its place. |
| `name` | required | Its name, as the MODS page shows it. |
| `version` | required | Its version, written as NuGet writes one: `1.0.0`, `1.2.0-test.1`. |
| `author` | | Who made it. |
| `description` | | What it does. |
| `game_versions` | required | The [game versions](#game-versions) it is made for. |
| `source` | | The GitHub repository, `owner/repository`, whose `Mods` folder holds it, so that **UPDATE** finds newer versions there. The game writes it for a mod installed from a repository. |
| `tags` | | Words it is found by. |
| `previews` | | Its preview pictures. |
| `options` | | Its [options](#options). |

## Descriptions, tags and previews

- **Description.** A mod's **DETAILS** show the whole of its description, after its version, maker and tags, a page at
  a time.
- **Tags.** A mod's **DETAILS** list its tags, **SEARCH** finds a mod by them, and SEARCH's **TAG** finds the mods with
  one of them. Give each tag once; case does not count.
- **Previews.** PNG pictures in the mod, by their paths in it, which **PREVIEWS** shows one at a time over the whole
  screen, in the order given. A preview is at most the game's screen, 256 by 224 pixels, and is shown as it is or
  enlarged the most whole number of times that fits: a 128 by 112 picture is shown twice as large. A screenshot of the
  game at its own size is 256 by 224. A preview larger than the screen is refused, not shrunk. On BROWSE a mod's
  previews are downloaded when **PREVIEWS** is chosen, so a player sees them before installing it.

## Options

Options are parts of a mod the player switches on and off on their own, on the mod's page. Each option's files lie in
the mod's folder `options/<id>/`, laid out as the mod's own files are, and are laid over the game only while the mod
and the option are both on.

```json
"options": [
  { "id": "heavy", "name": "Heavy", "description": "Samus falls harder.", "on": false },
  { "id": "floaty", "name": "Floaty", "description": "Samus jumps higher.", "on": true }
]
```

- **id**: lower-case letters, figures, `-` and `_`, beginning with a letter or figure; it names the option's folder.
- **name**, **description** (optional): as the mod's page shows them. The description is shown while the cursor is on
  the option, in two lines at most.
- **on**: whether the option is on when the mod is installed, until the player switches it.

Each option the mod lists has its folder, and `options/` holds nothing else. The options that are on are laid over the
mod's own files, and an option higher in the list over those below it where both give a value. The player's choices
are kept when the mod is updated, for the options it still has.

## TAS SYNC

With **TAS SYNC** on, play is held to the original game's, frame for frame, and whatever may change play is set aside.
A mod's own files, and each of its options, are judged apart. A part is only look or sound, and stays on under TAS
SYNC, when every file in it is one of these:

- pictures (`.png`);
- sounds and music (`.ogg`), and music tracks (`.pcm`, `.wav`);
- a sound's list of layers (`.layers.json`);
- languages (`languages/`);
- filters (`filters/`);
- Samus's colours (`samus/colours.json`);
- the pictures' names (`pictures.json`).

A mod with any other part shows CHANGES PLAY among its details. To let players keep a mod's looks under TAS SYNC, put
what changes play in an option.

## Game versions

`game_versions` is a range of versions as NuGet writes one:

| Range | Game versions |
| --- | --- |
| `1.5.0` | 1.5.0 and every later one |
| `[1.5.0, 2.0.0)` | from 1.5.0, up to but not 2.0.0 |
| `[1.5.0, 2.0.0]` | from 1.5.0 to 2.0.0 |
| `(, 2.0.0]` | up to 2.0.0 |
| `[1.5.0]` | 1.5.0 alone |

A square bracket takes its end in, and a round one leaves it out. A test version comes before its release, so
`1.5.0-test.3` is before `1.5.0`: write `1.5.0-test` to take in 1.5.0's test versions too. A game you built yourself
has no version, and takes every mod.

## Trying it out

Zip the mod's folder, `mod.json` at the top of the zip or at the top of its one folder, and **IMPORT** it on the MODS
page. Import it again after a change: a mod of the same id takes the place of the one installed, keeping its place in the
order, whether it is on, and how its options are switched. If it cannot be installed, the page says why, and what was
installed stays as it was.

## Publishing it in a repository

Any GitHub repository holds its mods as the game's own does, in a folder `Mods` at its top. Players add it on BROWSE's
**REPOSITORIES** as `owner/repository`.

```
Mods/
├── mods.json
└── my-mod/
    ├── 1.0.0/
    │   ├── samus/
    │   │   └── samus.json
    │   └── previews/
    │       └── 1.png
    └── 1.1.0/
        └── ...
```

`Mods/mods.json`, the repository's version manifest, names each mod by its id, with each version of it and the game
versions it is made for. A version's files are in `Mods/<id>/<version>/`.

```json
{
  "mods": {
    "my-mod": {
      "name": "My Mod",
      "author": "Me",
      "description": "Samus jumps higher in water.",
      "versions": {
        "1.0.0": "[1.5.0, 1.6.0)",
        "1.1.0": "1.6.0"
      },
      "tags": ["physics", "water"],
      "previews": ["previews/1.png"],
      "options": []
    }
  }
}
```

The keys are the manifest's, but for `versions`, which takes the place of `version` and `game_versions`. `previews`
are paths in each version's folder. The game writes an installed mod's `mod.json` from this entry, with `source` the
repository.

The game reads the repository at its newest commit, and checks every file it downloads against the hash GitHub gives of
it. A version's folder holds no `mod.json`, no submodules and no files kept by Git LFS. **BROWSE** offers each mod at its
newest version made for the player's game, and **UPDATE** installs a newer one.

## Sharing it as a file

To share a mod as a file, zip its folder as for [trying it out](#trying-it-out). Give it a `source` to let **UPDATE**
find newer versions in your repository.

## Kinds of mods

- [Custom music (MSU-1 packs)](custom-music.md): **IMPORT** an MSU-1 pack as it is, or make a mod of tracks named for the
  pieces they replace.
- [RetroArch shader filters](retroarch-shaders.md)
- [Samus sprite sets](samus-sprites.md): **IMPORT** a SpriteSomething sheet, which the game makes into a mod, or make a
  mod of her pictures and colours yourself.
- Languages: a file in `languages/`, named for the language, holding every name of the English file, among them
  `language`, the language's own name, and `language_flag`, its country's flag in Unicode (`"🇧🇷"`), which the
  LANGUAGE option shows beside it.
- Physics: a mod's `samus/samus.json` gives the values of how Samus moves that it changes, and switches on, in its
  `rules`, any of the rules the game has that the original does not: `landing_holds_still`, `respin`, `quick_morph`,
  `backflip` and the rest of the game's list.
- Weapons: a mod's `samus/weapons/<weapon>.json` gives the values of a weapon it changes, its waits between shots among
  them. A weapon's forms with each set of equipment, its `variants`, are named by their beams (`wave_ice`,
  `spazer_plasma`, `hyper`), so a mod changes one by its name.
- The randomizer: a mod's `randomizer/randomizer.json` switches on the page of the randomizer's features after the
  difficulty, and gives what new files are randomized by: which features the page begins with (`items`, `areas`,
  `map`) and on which difficulty (`difficulty`: `easy`, `medium` or `hard`), the areas whose doors stay as they are
  (`kept_areas`), what each of the three difficulties counts on (`difficulties`, all three given: the techniques and named
  strats, `techniques` and `notables`, the shortest runway to charge the speed booster on, `runway`, in a heated room,
  `heated_runway`, and to roll at full speed after, `ball_runway`, how many updates of a shinespark's charge it spares the
  player, `charge_spared`, how many times over the energy that heat, lava and acid take of one who loses no time it counts
  on, `energy_share`, how good it counts on the player being at the fight with each boss, from 0 to 1, `phantoon`,
  `draygon`, `ridley`, `botwoon` and `mother_brain`, and how many times over Map Rando's
  timings a world of MAP gives the player to escape in, `escape_timer_multiplier`), the capacities a player begins with
  (`starting`), how many pairs of doors a world of MAP is dealt of each colour (`doors`: `red`, `green`, `yellow`), how the items are placed (`placement`, each item by its data file: how
  many times over their even share those not placed before are placed at each step, `rate`; which come likelier `early` and
  `late`, and the one that comes `last`; which fill a place that opens nothing, `fillers`, and one of which is placed as soon
  as there is room, `early_fillers`; two that come in that order, `in_order`, and two that trade places at random, `traded`;
  and the share of the ammunition found that the logic counts on, `ammunition_counted`), and how many layouts and seconds of processor time it may take (`attempts`, `seconds`). Its logic is
  `randomizer/logic.json` beside it, the maps MAP draws from `randomizer/maps.json` (each map: every room's place,
  `places`, as its room and `area|column|row`, and where every exit that leads anywhere leads, `leads`, each as
  `room|exit`, a room named by its scene's path within `res://game/rooms/` without `.tscn`, as `crateria/landing_site`;
  an exit it names not leads nowhere and is walled up; beside the maps, `shapes`, the cells a room takes on them where they
  are not its own, as rows of `#` and `.` parted by `/`), and the escape's timings a world of MAP is timed
  by, `randomizer/escape.json` (where it begins, `start`, and ends, `ship`, each a `room`, named as the maps name rooms, and an `exit`, and each room's
  `ways` from one exit to another, `from` and `to`, in `seconds`, the share the multiplier does not scale, `unscaled`,
  and Map Rando's conditions it holds under, `requires`). The project's own Randomizer mod is one.

## Examples

The game's own repository's [`Mods`](../Mods) folder holds three:

- **Example** changes one word: the title's PLAY reads START.
- **Super Metroid Redux** is made of options, its **Physics**, its **Heavy Physics** (laid over the physics where both
  are on), its **Weapon Cooldown** and its **One-Shot Doors**, each a folder of data files that give only the values
  Redux changes. One-Shot Doors gives each red door cap's `health` as 1 (`objects/door_cap_red_<side>.json`), so one
  missile opens it.
- **Randomizer** randomizes a new file, from game version 2.0.0: its `randomizer` folder gives the logic, the maps and
  the page's settings, its three difficulties among them.
