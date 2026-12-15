# Mods

**English** · [Español](mods.es.md)

A mod changes what the game shows, plays or uses: its pictures, music, sounds, words, filters, or the values its play
is made of. Mods are found, installed, switched on and off, ordered, updated and uninstalled on the **MODS** page of the
title screen. They are kept in the game's own data, so an update of the game, and the assets being made again from your
ROM, leave them as they are.

## The MODS page

On the title screen, choose **MODS**. The page reads what the repositories offer as it opens; on **INSTALLED**,
**BROWSE** and **SEARCH**, a mod you have installed of which a newer version is offered shows an up arrow (↑) before
its name.

- **INSTALLED** lists the mods you have installed, from the top of the order down, each **ON** or **OFF**. Choose one
  for its page:
  - **ENABLED** switches it on or off.
  - Each of its options, if it has any, by the name the mod gives it, switches that part of the mod on or off on its
    own. With the cursor on an option, the page says what it does.
  - **DETAILS** shows its details, a page at a time: **MORE** turns the page.
  - **PREVIEWS**, for a mod with preview pictures, shows them over the whole screen. Confirm, tap, or press or swipe
    left and right for the next and the one before; cancel goes back.
  - **MOVE UP** and **MOVE DOWN** change its place in the order. A mod higher in the list wins over the mods below it.
  - **UPDATE**, for a mod from a repository, installs the newest version there made for your game, if it is newer than
    the one installed.
  - **UNINSTALL** takes it away.
- **BROWSE** lists every mod the repositories offer your game: the game's own repository, always, and those you add.
  Choose one for its **DETAILS** and **PREVIEWS**, and **INSTALL** it, **UPDATE** it to a newer
  version, or **UNINSTALL** it.
- **SEARCH** finds mods among them:
  - **SEARCH** asks for words, and finds the mods whose name, maker, description or a tag holds them. Type them and press
    Enter; Escape, or cancel on a controller, puts the asking away.
  - **TAG** finds the mods with one tag; choose it again for the next tag, and after the last, **ALL**.
  - Until you give either, it lists none. Choose a mod it finds as on BROWSE.
- **REPOSITORIES** lists the repositories. **ADD REPOSITORY** asks for a GitHub repository, as `owner/repository` (a
  `https://github.com/...` address works too); choose one you added to **REMOVE** it. The mods you installed from it
  stay.
- **IMPORT** opens your system's file chooser. Choose a mod's archive (`.zip`); a RetroArch shader pack's zip as you
  downloaded it, or a single shader (`.slang`, `.glsl`), which the game installs as a mod of its own
  ([RetroArch shader filters](retroarch-shaders.md)); or a
  SpriteSomething sprite sheet (`.png`), which the game makes into a sprite set and installs as a mod of its own
  ([Samus sprite sets](samus-sprites.md)); or an MSU-1 music pack, as its zip or as any one of its tracks (`.pcm`), which
  brings the rest of its folder ([Custom music](custom-music.md)).

A mod's **DETAILS** give its version and maker, the game versions it is made for, the repository it is from, whether it
changes play, its tags, and what it does.

A mod installed under the same id as one already installed takes its place, keeping its place in the order and whether
it is switched on. If a mod cannot be installed, the page says why, and what was installed stays as it was. Nothing is
downloaded unless you ask: a repository is read when you open **BROWSE**.

## How mods are laid over the game

Every file the game reads is looked for in the mods that are switched on, from the top of the list down, and then in
the game's own assets.

- **A file** (a picture, a sound, a piece of music) is read from the first mod that has it.
- **A data file** (`.json`) is read value by value: each value comes from the first mod whose copy of the file gives
  it, and a value no mod gives comes from the game's own. A mod changes only the values it names, however deep in the
  file they lie. A value a mod gives as `null` is `null`: the mods below it, and the game's own, are not asked for it.

A mod's options that are on are laid over the mod's own files, an option higher in the mod's list over those below
it.

## TAS SYNC

With **TAS SYNC** on, play is held to the original game's, frame for frame. A mod that may change play is set aside
then. A mod's own files, and each of its options, are judged apart: a part is only look or sound when every file in it
is one of these, and only those parts stay on under TAS SYNC:

- pictures (`.png`);
- sounds and music (`.ogg`), and your own music tracks (`.pcm`, `.wav`);
- a sound's list of layers (`.layers.json`);
- languages (`languages/`);
- filters (`filters/`);
- Samus's colours (`samus/colours.json`), which a sprite set gives;
- the pictures' names (`pictures.json`).

A mod's details say CHANGES PLAY of a mod with any part that holds anything else.

## Game versions

A mod says which game versions it is made for as NuGet writes a range of versions:

| Range | Game versions |
| --- | --- |
| `1.5.0` | 1.5.0 and every later one |
| `[1.5.0, 2.0.0)` | from 1.5.0, up to but not 2.0.0 |
| `[1.5.0, 2.0.0]` | from 1.5.0 to 2.0.0 |
| `(, 2.0.0]` | up to 2.0.0 |
| `[1.5.0]` | 1.5.0 alone |

A square bracket takes its end in, and a round one leaves it out. A test version comes before its release, so
`1.5.0-test.3` is before `1.5.0`: write `1.5.0-test` to take in 1.5.0's test versions too. **BROWSE** offers each mod at
its newest version made for your game, and **IMPORT** installs only a mod made for it. A game you built yourself has no
version, and takes every mod.

## Making mods

How to make a mod, give it options, tags and previews, and publish it: [Making mods](modding.md).
