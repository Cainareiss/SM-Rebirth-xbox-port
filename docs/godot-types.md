# Godot type system

This is the list of the kinds of thing the project is made of: what each one is, what it owns, what it
manages, what it must not do, where it lives, and why it is shaped the way it is. It sits under
[the v1.0.0 manifesto](v1.0.0-manifesto.md) and beside [the architecture guide](godot-architecture.md).

**Work extends this system. It does not invent beside it.**

- Everything built is an instance of a type listed here. Section 2 decides which type; section 10 places every kind
  of thing the game contains.
- The system is closed at the top: no new base class, no new shared service, no new top-level folder, no new
  category of thing. The engine's shared services are exactly `Progress`, `GameRandom`, `GameClock`,
  `SoundRequests`, `Options`, `Camera`, `AudioDirector`, `InputSampler` and `ContentLibrary`; this game adds its own as
  session services (`SuperMetroid.CreateServices`), `Escape` the chief of them.
- It is open everywhere below that. No section here is complete, and none is meant to be. Each ends with a note,
  **Why, and extending it**, that says what the section is for and how to grow it. When the work meets something a
  section does not cover, the agent extends that section by its note and section 0, builds it, and writes the
  addition into this document in the same change. It does not stop to ask, and it does not build something this
  document would not describe.
- Which type a thing is depends on what it is in the game, never on where the old code filed it.

## 0. How this system was designed

Every section below was produced by the same few moves. To extend any of them, make the same moves.

**The goal.** The project is a metroidvania engine with Super Metroid as its first game. When Super Metroid is
finished, its code and assets are removed and a different game is built on the engine. So every decision is judged
twice: does it make Super Metroid play right, and does it leave the engine something a different game would want.

**The moves.**

1. **Take a thing apart into the independent things it is made of.** A door looked like one thing. It is a solid
   object that takes damage, and a region that leads to another room, and neither needs the other. Whenever one
   thing has two jobs that could exist apart, it is two things. The test: can you imagine either half used alone?
   A wall that takes damage with no exit behind it; an exit with nothing in front. If yes, split.
2. **Turn differences into settings, not types.** Blue, red, green, yellow and grey doors are one `Barrier` with
   different numbers. When several things differ only in amounts, in which kinds they accept, or in which of a few
   choices they take, they are one type with settings. A new type is for a new behaviour, never for a new value.
3. **The engine owns the rule; the game owns the names.** The engine knows that a barrier is damaged by listed hit
   kinds. It does not know what a missile is. Anything that is a list of this game's particular things (weapons,
   items, liquids, bosses, events) is a name the game supplies, and the engine's rule refers to names.
4. **The thing whose state changes owns the behaviour.** The room reports heat; the player takes the damage. The
   projectile delivers a hit; the target decides what it does. Nothing reaches into another thing to change it.
5. **Shared logic moves down.** If two things of this game do the same thing, it belongs in the engine: in their
   base class if they are the same kind of thing, in a component if they are not.
6. **A state holds its own data.** Anything with modes is a state machine, and data that only means something in
   one state exists only in that state. If a combination of fields can describe something impossible, the design
   is wrong.
7. **Values live in files.** Behaviour and structure are in the project; every number and word is in a data file
   and still shows in the editor.
8. **Start from the plain version.** The engine does what a sensible new game would want. Super Metroid's oddities
   are added on top, in the game's code, through a named place the engine offers.

**When something does not fit.** In order: check whether it is really two things (move 1). Check whether it is an
existing type with a setting it lacks (move 2), and add the setting. Check whether an existing type's rule needs
one more choice, and add the choice. Only when it is a new behaviour that no listed type has does it become a new
kind, component or state, added by section 9's recipe, and placed by the question "would a different metroidvania
want this, unchanged?"

## 1. Project structure

The project has three layers. The split is the point of the design. Beside them, outside `godot/`, is the shared core
(`core/`): what the game shares with the asset extractor and the map maker and needs no Godot, the exact numbers
(`Rebirth.Core/Shared/`), the classes of the data files (`Rebirth.Core/Values/`, laid out as `engine/` and `game/` are) and
the randomizer's logic (`Rebirth.Randomizer/`).

| Layer | What it is | Rule |
| --- | --- | --- |
| `engine/` | A metroidvania engine: the loop, collision, rooms and world logic, and every game system and piece of shared logic, including the base classes that say what an enemy, a player, a projectile, a pickup, an item and a room object are and do. | Contains nothing a different metroidvania would not also want. It never names Samus, an enemy, an item or a room of this game, and never references `game/`. |
| `game/` | Super Metroid, in code: the particular things. Samus, each enemy, boss, item, weapon, room, screen and sequence, each a thin class on an engine base plus its own behaviour. | Depends on `engine/`. Holds only what is specific to this game, including `game/compatibility/`. |
| `assets/` | Super Metroid's art, audio, room layouts and every value (stats, timings, text), produced from the player's ROM. | Never committed, never shipped. Plain files in neutral formats. |

```text
godot/
  project.godot
  assets/          the asset extractor's output; git-ignored, never shipped
  engine/
    core/          GameSession, GameLoop, GameMode, Progress, SaveFile, Options, SoundRequests
    shared/        the values of section 4
    collision/     CollisionWorld, Collider, Mover
    input/         InputSampler, GameInput, GameAction, the input sources (the player's devices, a recording)
    audio/         AudioDirector
    content/       ContentLibrary, the values-from-files mechanism, the asset file formats
    actors/        Enemy, Projectile, Pickup, Effect, Remains
      player/      Player, its standard states, Inventory, Weapons
      movement/    the shared ways of moving (section 6)
      components/  Health, StateMachine, State, TimelinePlayer, ActorVisual
    world/         Room, Terrain, Liquid, RoomEffect, Backdrop, Camera, ShownView, ViewReach, CameraZone, Trigger, RoomExit,
                   RoomObject, RoomSequence, RoomPlace, WorldIndex, WorldLayout
      objects/<name>/    the general-purpose room object kinds
    ui/            ScreenLayer, ScreenCover, ScreenFade, PixelFont, PixelText, TypedText, MessageBox, MessageLettering, WrittenMessage, MapView, Cinematic
    tests/         checks of the engine, using only the engine's own stand-in content
  game/
    game_definition      this game's GameDefinition, the one thing the engine is pointed at
    samus/         Samus, her states, weapons, abilities, visuals
    enemies/<name>/      one folder per enemy
    bosses/<name>/       one folder per boss
    effects/       this game's own effects
    objects/<name>/      room object kinds only this game has
    rooms/<area>/  one scene per room, with that room's RoomSequence beside it if it has one
    hud/  pause/  menus/  cinematics/  escape/  assists/
    settings/      the player's settings, and the looks shown as they have them
    saves/         a cartridge's saved games, read into this game's
    sprites/       a SpriteSomething sheet made into Samus's pictures
    musicpacks/    an MSU-1 pack made into a mod
    filters/       RetroArch's shader presets, read and written as Godot's shaders
    fonts/         the fonts the menus' words are written in, each with every file of its archive (credited in `CREDITS.md`)
    icon/          the game's icon, an original drawing (#4777): its SVG, the project's icon, and the pictures each
                   platform's export takes, every one drawn and rendered from the vector by `tools/icon/make_icon.py`
    data/          the names this game's code refers to: its items, story events, hit kinds, music and sounds
    randomizer/    the randomizer a new file may be made by: its settings, its logic, its pool of maps, its fill, its
                   shuffle of doors between areas and its proof that a world can be finished
    maps/          the areas' maps as the world's layout lays its rooms (AreaMaps)
    compatibility/ this game's oddities that plug into the engine
    tests/         checks of this game's things, and the recorded movies' playing
    tools/         what records and renders the game; never in an exported game
```

- A folder for one thing holds that thing's scene, scripts and settings, and nothing else.
- Something only one thing uses lives in that thing's folder: its states, a projectile only it fires. Something
  several things use lives in the shared folder for its type.
- C# files are named for their one class. Scenes and resources use Godot's snake_case. Namespaces mirror folders.
- **This game's names** (equipment, amounts, hit kinds, areas, bosses, story events, music, sounds, actions) are
  lists of constants in `game/data/`, one class per list. Code refers to the constant; data files, scenes and saves
  write the name itself. Every name is lower-case words joined by underscores, because a name is also a file name
  and a key in a text file. A boss's defeat is the fact `<boss>_defeated`. The lists were written from the old
  code's lists. A sound only a data file names is named there and not in the list.
- `game/SuperMetroid.cs` is this game's `GameDefinition` class and `game/game_definition.tres` its resource, which
  the project setting names. Samus's files are in the namespace `Game`, for the reason the player's are in
  `Engine.Actors`.
- The engine's stand-in content for its tests is a minimal player, a test enemy, a small hand-written room layout
  and a test `GameDefinition`.

**Stripping the game.** Deleting `game/` and `assets/` leaves an engine that still builds and passes its own
checks. Everything of Super Metroid is under those two folders and nowhere else: no Super Metroid name, file or
setting in `engine/` or at the project root, and the game is named by one project setting (its `GameDefinition`),
not by engine code.

**Engine or game.** Is it a system or shared logic, or is it one particular thing? Every game system, and all logic
shared by this game's things, is engine. Only the particular things are game.

- An engine base class distils what its kind of thing is and does, completely enough that a new game's version is
  a thin class on top. `Enemy` is what a metroidvania enemy is. The Waver is only what makes a Waver a Waver.
- When two things in `game/` share logic, that logic moves into the engine. `game/` holds no shared helpers and no
  base classes of its own.
- The engine never contains a list, a count or a name of this game's content.
- The test for a single line of code: would a different metroidvania built on this engine want it, unchanged?

**The compatibility layer.** Some of this game's behaviour is odd in a way no new game would want, yet it touches
something the engine owns: how a collision edge is tested, how a sound request is refused, what happens to
something that leaves the room.

- The engine does the plain, sensible thing by default, and where this game needs something else it offers a
  narrow, named place to supply it: an option on a call, or a small interface with a default.
- `game/compatibility/` holds this game's answers, each a small class named for what it does in the game, with one
  line saying what it reproduces.
- An oddity that belongs to one enemy, item or object of this game is not compatibility; it is ordinary code in
  that thing, which is already in `game/`.
- If removing `game/compatibility/` would leave dead code in the engine, that code was in the wrong layer.
- What is there now: `CartridgeRandom`, the cartridge's own sequence of random numbers, and `FrameRandom`, a session
  service that draws one number as every update of play opens (`IUpdateOpener`) and uses none, as the cartridge did
  every frame before Samus, the enemies and the room acted: much of this game reads the number last drawn
  (`GameRandom.Last`) without drawing, and sees a fresh one each update only so.
  It also stirs the number each time lava or acid moves (`ILiquidWatcher`), in view or out of it and before the
  update's number is drawn: the two halves of the number change places, as the cartridge's liquid step does. The
  first move of a room's liquid after the room is set up stirs nothing, as the cartridge's first pass only starts its
  liquid: the engine's liquid only begins its motion on that move and tells no watcher of it.
  `CartridgeBodyReadings` is how the cartridge reads Samus's body for the blocks she is in (`IBodyReadings`, which
  the engine asks of the game and has no reading of its own for): her feet; her middle where it lies in another row
  of tiles; and her head only where it lies in another row than her feet and the two rows' numbers, combined bit by
  bit, do not give her middle's row, so that thorns at her head pass her over at some heights and hurt her three
  pixels on.
  `CartridgeSpeedReadings` is how the cartridge reads Samus's speed across against its limits (`ISpeedReadings`,
  which the engine asks of the game and has no reading of its own for): whole pixels and fraction each on its own, by the sign of
  their difference within one pixel's range, so that a fraction more than half a pixel over a limit's reads as
  under it. It reads how fast she moves up or down the same way (`ReachesWhole`), from the size of her speed the
  way she is held to be going (`Player.HeldSpeedUpOrDown`): the speed of a moonfall, or of a rise worn past its
  top, is a rise's run below nothing, which the cartridge holds at the top of its range and reads as below
  whatever a fall is asked about. So a moonfalling ball does not rebound, the landing is no hard one, no fast fall
  shows, and the Baby's drain does not cut it.
  Samus's body is moved as the cartridge moves it (`SuperMetroid.BodyMoves`): each move is tried only where it
  would end (section 7, "How much of its way a move tries"), so she keeps her part of a pixel beside what she has
  not yet run into, rests at the far end of her pixel on the ground and against a wall to her right, passes what a
  fast move steps over, is not stopped by a frozen enemy she is already inside, and is put on a slope's surface
  under her middle however steep the step. A taller form is fitted the cartridge's way too (`Samus.FitForm`, in
  `Samus.Forms.cs`): the body she has feels for the growth above and below with moves that are tried and not made
  (`Mover.TryDown`), for something solid and then, apart, for the blocks, a growth of half a block or more in two
  goes; with nothing either way she grows about her middle; stopped one way she is moved the other by what the
  growth lacks, or stays as she is when there is no room for that; stopped both ways she is put in the crouch, or
  stays the ball. The tries leave her the part of a pixel a stopped move would have.
  `CrashOrbitTravel` is how far a shinespark crash's echoes have circled, which the cartridge keeps in the height
  of the first echo let go and does not start over: a crash counts its circling on from what the last crash, or
  that echo while it flew, left, and entering a room leaves nothing; it moves the update she is free again.
  `EnergyFraction` is the part of one energy she holds beyond her whole energy: ongoing damage (heat, lava,
  acid, spikes, a chewing plant) comes off it first and borrows a whole energy the moment it asks for more than is
  held, so such damage takes an energy on its first update; a suit divides the damage counted in 256ths.
  `LeftoverStridePace` is the pace of Samus's stride that the cartridge never wrote: the boost's echo let in with as
  many sounds waiting as the boost has stages picks a stage past the last, whose first picture lasts what Ridley's
  getaway from Ceres left there as it last drew his wings (`CeresGetaway`, from `objects/ceres_getaway_wings.json`,
  telling it), or nought before it has. It is one of the session's services, and a game begun again leaves it as it stands: the cartridge keeps it from power-on.
  `CartridgeAngles` is the cartridge's own sines, its aim at a point and the products it makes with them, for
  everything of this game that reckons with an angle (every enemy, boss and shot, Samus's grapple beam, the cone
  of her X-ray scope and the edges of the beams drawn as wedges, the sparks of the statue hall): the half wave in 65535ths and in 256ths with what is finer
  dropped, the fine sine that peaks at 32767, the aim read from a slope counted round, a speed along an angle in
  256ths, a whole speed's share along an axis, a length's reach rounded down, the short product that places a thing
  on a circle, and the grapple beam's own angle, counted clockwise from up. The engine's
  `Turns` are the engine's (rounded, in 65536ths) and give other numbers; an enemy takes the member its cartridge
  code takes (the engine hands out the sine's share of any peak, `Turns.HalfWave`, for such a table).
  `CartridgeColours` is the cartridge's arithmetic on a picture's colours, for a boss whose colours depend on what
  it is doing: such a boss works out the colours it shows from changes of colours written as data, each settled
  colouring once, and shows them on its visuals under its own name (`IRecoloured.Recolour`), not by steps that play
  by themselves (`ColourSteps`). One change laid over another takes the later's word on every colour it names; a fade
  part of the way from one to another moves each of a colour's red, green and blue by the cartridge's own thirty-two
  steps of brightness, the difference times the fade's step over its steps, cut off toward nothing, as the
  extractor's fades written ahead of time do. The Torizos' colourings, fades and belly's glow are worked out so.
  `EnemyView` is the cartridge's view for its enemies, which is not the screen: a square of 256 pixels each way from
  the camera's corner, so reaching further below than the screen shows, its right and bottom edges counted in
  (`Contains`, widened on every side by a margin where an enemy asks for one); where play goes by all the display
  shows (TAS SYNC off, `GameSession.PlayView`), that besides, so an enemy the wide display shows is in it (#4516). An
  enemy that counts as on screen by it, or is heard only inside it, asks it (`Contains`, or its edges, `Of`: the pipe
  bugs, the Zeb and Zebbo too, #4564, the Zoa, the shutters, the Evir's spine ball, the small Kraid, the Magdollite's
  hand, the Yapping Maw); one whose cartridge code has a window of its own (the Rinka, Ridley in Norfair, Mother
  Brain's turrets and rings, the work robot) keeps that in itself, measured about the camera as the cartridge's is and
  grown on each side by as far as the part of the room play goes by reaches past the camera's view there
  (`AboutPlay`), or measured from that part itself (the Rinka's window, #4564, and where its source forms one, #4568):
  every window an enemy acts, is heard, or vanishes by. With TAS SYNC on each is the cartridge's own. A distance an
  enemy keeps from Samus (the Rio's swoop at 160 pixels across) is no window and stays as it is.
  `KeptScrollCells` is the cartridge's fifty scroll cells, which outlive each room: a room with an explicit scroll
  layout loads all fifty (its own screens and what the layout's load writes after them, from
  `rooms/scroll_layouts.json`), a room with none writes only its own, and the camera reads the cells past a room's
  own screens at its edges. A read past the fifty reads, as the cartridge's does, the copies of the explored map it
  keeps (`KeptExploredMaps`), area by area, each run of eight cells of a row as one screen; a read past the eighth
  copy is of memory this game does not keep, and fails.
  `KeptExploredMaps` is those maps, apart from what the game shows as explored (`Progress`, the pause's map and the
  minimap, which it does not change): one live map, which a session service's update marks where Samus is (and
  Ridley's arena, as he begins in Norfair) whatever area she is in, and a copy for each area. A door into another
  area stores the live map as the copy of the area left and loads it from the copy of the area entered, with the
  next room loaded and before it plays, unless the door says it does not (`Door.ExchangesExploredMaps`, written by
  the room generator: only the escape's door from the Climb down into Tourian). Saving stores it as the copy of the
  area saved in; choosing a saved game sets the Zebes areas' copies from what the cartridge's save would have kept
  of it (an area's exploration in runs of eight cells of a row, from every eighth column, only the runs with a cell
  that can be discovered, which is a cell the area's map charts, `Area.Cells`; the game's own save keeps all that
  was explored), clears Ceres's and loads the live map from the copy of the area it is kept in
  (`GameLoad.SavedArea`), and loading a game sets the copies so again; the
  landing on Zebes after Ceres loads the live map from the landing's area. A new file clears the copies; a cleared
  file and the title's start clear them and the live map; a demo clears the Zebes areas' copies. A death or a load
  begins nothing of it again, so the live map carries what one game or demo explored into the next.
  `CartridgeSounds` is the cartridge's way with sound (`ISoundFlow`), which is part of how the game plays: a door
  waits for the sounds and the music waiting to run out, and the speed booster reads how many sounds were waiting.
  A song the cartridge plays sound effects in (Ceres's explosion, with Samus aboard or not) is written by the extractor
  as its music and, apart, a sound of its sound effects, split by the samples they play, both rendered whole so they
  keep step (`audio/music_sound_effects.json`); while it plays, the flow says its sound effects are heard with it (#4743).
  Whether each piece loops, as the cartridge plays it, is written by the extractor apart from the music's files
  (`audio/music_loops.json`), and the flow says it of the music playing (`ISoundFlow.MusicLoops`): the files are the
  player's to put their own in place of, with a loop or without, so they never say whether a piece loops (#4781).
  Every sound belongs to one of three libraries, told by the first part of its name ("samus", "enemy", "room"); a
  request that only stops sounds is named and asked for like a sound ("samus_stop", "samus_stop_spin_jump") and
  waits its turn like one. A library lets a sound in while fewer wait than its priority bears (one, three, six,
  nine or fifteen; fifteen is the most that wait), and one let in is dropped all the same while a door's passage,
  a demonstration or a power bomb's blast turns sounds away; while a demonstration plays, music asked for is dropped
  too, so the title's music plays on through it (#4544). On each turn a library hands its oldest waiting sound
  to the sound program and goes through a fixed exchange with it before the next (`SoundLibraryQueue`); the program
  takes up what it is asked every 512 of its samples, 534 of which pass in an update (`SoundProgramClock`). All of
  that is a count kept for the waits play depends on, and decides nothing that is heard: a sound is heard on the
  update it is asked for, on the channel of its library, however many wait, unless a door's passage, a demonstration
  or a power bomb's blast is turning sounds away, or its library will not have it heard over what it plays
  (`HeardLibraries`, from `audio/sound_hearing.json`), as the cartridge's sound program will not: a sound that takes
  its library's priority (a door's closing, the gunship's hatch) holds the library for the updates its data gives,
  or while it sounds, and the warning of low energy puts the room's library in low-health mode, in which only the
  sounds its data names are heard until one clears it. A sound heard takes its library over: its own hold or none. Music waits in a queue of its own, each
  piece at least eight turns once at the front (`MusicQueue`), and a change of music withdraws what every library
  asks for eight turns.
  The cartridge's music comes in sets, one loaded at a time (`audio/music_sets.json`: the set loaded at power-on
  and each set's theme). Loading a set waits its turn in the music's queue like a piece, stops the music, and makes
  the sound program drop what it was asked. A room whose version names a set that is not loaded has a silence and
  that set's load asked for; its music is then asked for unless it keeps what plays, or its piece (or the loaded
  set's theme, where it asks for the theme) is playing already and the set does not change. A version changes the
  music only when it is not the one last asked about, and never during a demonstration. Through a door only the set
  is asked for as the room is set up; the door's passage asks for the room's music when its wait for the music
  ends, and there a room that names no set is taken to differ from the one loaded, as the cartridge takes it. The
  game's own code asks for a set with `CartridgeSounds.AskMusicSet`.

**Why, and extending it.** The layers exist so the game can be thrown away and the engine kept. Everything else
here follows from that. When unsure which layer something goes in, imagine the fork: the new game has a different
hero, different enemies and different rooms, but it still has a hero who runs and jumps, enemies with health,
rooms joined by exits. If the new game would keep the thing and change only its numbers and looks, it is engine. A
new top-level folder is never the answer; a new subfolder under an existing one is, when a new kind of thing
appears (a new family of components, for instance), placed beside the things it is most like.

## 2. Deciding what type a thing is

Ask these in order and stop at the first yes.

1. Is it the player? **`Player`** for what any player does, **`Samus`** for what only she does.
2. Is it only looked at, with no collision and no effect on play? Short-lived: **`Effect`.** Part of a room's
   background: **`Backdrop`.** Part of an actor: a child of that actor's `ActorVisual`.
3. Was it launched by something to deliver a hit, and does it live on its own afterwards? **`Projectile`.**
4. Is it collected by touching it? Temporary: **`Pickup`.** Permanent: **`Item`.**
5. Does it have health that the player's weapons reduce, and does it act on its own? **`Enemy`.**
6. Is it solid, does damage or a signal open it, and does it otherwise do nothing? **`Barrier`.**
7. Is it part of the tile grid, and is everything it does one of the block rules? **A block**, however many
   tiles it covers.
8. Is it a region with no body? A screen whose scrolling something changes: **`CameraZone`.** A screen kept off the display alone until opened: **`ScreenClosedToDisplay`.** A screen closed to the camera that the display shows: **`ScreenShownToDisplay`.** A height the view is kept below: **`ViewFloor`.** Leads to another room: **`RoomExit`.** Does one
   thing on entry: **`Trigger`.** A body of liquid: **`Liquid`.** A room-wide condition: **`RoomEffect`.**
9. Is it a scripted sequence that belongs to one room? **`RoomSequence`.**
10. Is it a scripted sequence with no gameplay? **`Cinematic`.**
11. Otherwise it is a placed fixture: **`RoomObject`**, of a kind section 5 gives, or a new kind named for what it
    is.

Before accepting an answer, apply move 1 of section 0: is this one thing, or two?

Deciding who owns a behaviour:

- The thing whose state changes owns the behaviour.
- If two things change, each owns its own half and one calls the other's method.
- If a thing is part of something else and cannot exist without it, it is a child node of that thing. If it can
  outlive what made it, it is its own entity.
- If the same behaviour is needed by different types, it is a component. If it is needed by variants of one type,
  it is in that type's base. If it is needed once, it is where it is used.

**Why, and extending it.** The questions are ordered from the most specific kind of thing to the most general, so
that nothing lands in the catch-all (`RoomObject`) when it is really something narrower. If a new kind of thing
keeps landing on question 11 and none of section 5's kinds fits, that is the signal for a new room object kind. If
a new question is needed, it goes where it is more specific than everything after it.

## 3. Rules for every class

**Access**

- Members are private unless another type has to call them.
- State is changed only through its owner's methods. No public setters on gameplay state, no public fields.
- Nothing is made public only so a test can read it.

**Inheritance**

- At most one project base class between a Godot node type and a concrete class: `Waver : Enemy : Node2D`.
- The only base classes are `Player`, `Enemy`, `Projectile`, `RoomObject`, `Pickup`, `Effect`, `State`,
  `GameMode`, `RoomSequence` and `RoomEffect`, all in the engine. Each holds everything its kind of thing shares.
  No families in between, and no base class that only shares helpers.
- Behaviour shared by different kinds of thing is a component node, not a base class.
- A variant that differs only in values is the same scene with a different data file, not a subclass and not a
  second scene.
- Taking part in a phase of the game loop is an interface, never an empty virtual method.
- A capability one thing asks of another (can be latched onto, can be stood on, can be frozen) is an interface.

**Size**

- One entity per thing the player sees as one thing. Parts are child nodes.
- A class does the job this document gives its type. A second job belongs to another listed type.

**Why, and extending it.** One level of inheritance keeps each base class an honest statement of what a kind of
thing is, which is exactly what the fork inherits. Deeper trees are where "what an enemy is" gets smeared across
families. When several enemies share behaviour, the pull is to make a family base class; the answer is a component
(section 6, "Shared movement") or more in `Enemy` itself if every enemy has it. Access is tight so that the only
way to change a thing is to ask it, which is what keeps move 4 true.

**How the engine's code spells these rules.** The engine in `godot/engine/` is written; these are the conventions
it settled, and new code follows them.

- **Exact places beside Godot's.** Everything placed in a room has `new PixelPosition Position`, hiding `Node2D`'s
  floating-point one. Gameplay reads and writes the exact one only; `EntityNode.Show` copies it to the node once per
  update for drawing, and `EntityNode.StartingPlace` reads where a scene placed the node, once, as it enters its
  room. Nothing else reads a node's own position.
- **Distances in files.** A distance or speed is written in a data file as a plain number, so a player can read
  and edit fractions of a pixel: a `Pixels` value is written and read so by its own converter, and one a values
  class keeps as a number is turned into `Pixels` with `Pixels.FromNumber`. No arithmetic is done on the number.
- **What every placed thing shares** is in `EntityNode` (its place, its colliders, reading collider sizes from its
  data file), which is a set of functions the base classes call, not a base class.
- **Small interfaces name capabilities:** `IRoomEntity` (enters a room and has a place), `IPlaced` (present only
  when a condition holds), `IHittable` (takes hits), `ITriggerTarget` (can be told something by a `Trigger`),
  `IMoves` (a movement component: it is stepped and reports what it met).
- **Namespaces follow folders,** with two exceptions made so that code reads naturally: the player's files in
  `engine/actors/player/` are in `Engine.Actors`, because `Player` is both the folder and the class; and the
  project does not use C#'s implicit usings for threading, because `Barrier` is the engine's type.
- **An enemy can be asleep** (`Sleep`, `Wake`, its own methods): asleep, it is not stepped and cannot be hit, as
  one waiting for an encounter to begin. Separately, the room does not step an enemy further from the view than
  the room's active margin.

## 4. Values, resources and core

### Values (`engine/shared/`, `engine/input/` and the shared core's `core/Rebirth.Core/Shared/`)

| Type | What it is | Holds and does |
| --- | --- | --- |
| `Pixels` | An exact distance along one axis | Whole pixels plus a fraction of a pixel, the fraction always a non-negative part of one pixel. Adding, comparing, replacing either part alone, converting for display. Never floats. |
| `PixelPosition`, `PixelOffset`, `PixelVelocity` | A place in a room; a distance and direction; a signed speed | Each is two `Pixels`, across and down. A velocity is the offset moved in one update. Position plus offset is a position; position minus position is an offset. |
| `PixelRect` | Integer rectangle | A collider's shape. |
| `Facing`, `Aim` | Left or right; where a weapon points | Plain enums used by every actor. No per-actor direction enums. |
| `Countdown` | A timer in updates | Counts down, reports when it ends. |
| `GameRandom` | The gameplay random generator | One per session. Cosmetics never use it. It draws from the `IRandomSequence` the `GameDefinition` supplies (`CreateRandomSequence`), as this game's outcomes follow the cartridge's sequence; the engine has none of its own. |
| `GameAction`, `GameInput`, `Pointer` | An action by name; one update's input; the pointer in it | The engine names its standard actions; a game adds its own by name. A `GameInput` says which actions are held and which were newly pressed, and whether anything at all is held or was pressed, and which of the devices' buttons went down since the update before, by the names bindings use (`GameInput.ButtonsPressed`, which each input source gives: `IInputSource.TakeButtonsPressed`); it can be given on without one action, for something that must not see it, or with more held and pressed (`With`), as a game reads its buttons for play (`GameDefinition.InputOfPlay`). Whether exactly the same is held as in another (`HoldsSameAs`: the crystal flash's chord, the Golden Torizo's code, a Beetom shaken off) is asked of play's actions alone: the menus' own (`GameAction.Menus`) are on the same buttons, and are left out (#4958). It holds the pointer (`GameInput.Pointer`, which a source gives: `IInputSource.TakePointer`, none for a source that has none), #4627: the pixel of the display it stands in, whether it moved, was pressed or asked to go back, and its wheel's steps; carried into an item's own coordinates (`Pointer.On`, `IsOver`), and read by a menu as the choice it marks and whether it takes it (`Pointer.Asks`). Going back is cancel or the pointer's (`GameInput.AsksBack`). It holds the fingers on a touch screen (`GameInput.Touches`, which a source gives: `IInputSource.TakeTouches`, none for a source that has none), #4814; each finger a `Touch`, its number kept while it stays down (#4846); a finger is the pointer's tap as it lets go (`Pointer.Tapped`) or its swipe as it moves, a step an update (`Pointer.Swiped`, a `Swipe`, #4844), and `GameInput.WasAsked` is a press or a swipe of a menu direction, as the menus read them (#4836-#4838); a tap's take flashes and waits out the flash (`TapFlash`, `TapTake`). The engine names `FaceLeft` and `FaceRight`, turning to face a way without moving, which no button gives and which are not among its standard actions: the player reads them as `Player.FaceAsked`, and standing or crouched turns as a tap of that way turns them. |
| `Rumble` | A rumble the player feels: how hard and for how long | Felt only: nothing of play reads it. Asked of `SoundRequests`, and felt on the source of the player's actions (`IInputSource.Feel`): on a computer the controller whose button was last pressed (`DeviceInputSource`), a heavy rumble on its strong motor and a light one on its weak motor, nothing while the keys, the mouse or a finger were used after it; on a phone or a handheld the device itself, by touch or its own buttons, as Godot rumbles no controller there (the Android build asks leave to vibrate); a recording played, or any source with no device in the player's hands, feels nothing; and nothing is felt while the game has rumbles off (`GameDefinition.FeelsRumbles`, asked as each starts; this game's HAPTICS on the CONTROLS page, on by default). Data writes one as `{ "strength": "heavy", "updates": 30 }`. | Change anything of play, or be felt by a recording played. |
| `GameClock` | The count of updates played that count | One per session. Anything that acts "every N updates" reads it. Nothing keeps its own global counter. An update counts unless the mode that played it says otherwise (`GameMode.CountsOnClock`): a message box's updates do not, the one that hands back among them, so what is timed by the clock stands still with what the message covers. A game that starts over within a session starts the count over (`Restart`). Time that passed for the game with no update of it, as while its host loaded something, is passed on it (`Pass`). The count may come round to zero after a number of updates the game's definition gives (`ClockPeriod`; never, unless it says). Beside it runs a second, short count of the same updates (`ShortUpdates`, with its own `ShortClockPeriod`), which a game may start over by itself (`RestartShort`): this game's door does on every update from placing Samus for the next room's load to finishing its scroll, so that what is timed by the short count begins together in the next room. To tell one update from another, whatever the clock counts, there is the session's `UpdateNumber`. What is timed by the enemies' passes and not by the clock reads the session's `EnemyPasses`: one for each update of a room, held still or not, and one for each update of a passage between rooms on which the enemies take their turns; kept from room to room and started over with the game. |
| `HitKind` | A named kind of damage | The engine provides contact and hazard. The game names the rest (here: each beam property, missile, super missile, bomb, power bomb, each special attack, each body power). |
| `Hit` | One hit being delivered | A damage amount, the set of `HitKind`s it carries, its direction, who caused it (`Source`: a shot's launcher, not the shot), where what delivers it is as it lands (`At`, a shot's place), whether what it harms makes no cry of its own (`Quiet`), and how many updates fewer than usual what it harms shows the hurt (`FlashFewer`). |
| `Condition` | A yes-or-no question about the game's state, held as data | One of: a named fact in `Progress` is set; this room has no live enemies; the world has given the player a named piece of equipment; the world has given the player room to carry some of a named amount (what she carries over a reset of the world, which the world has not given her, answers neither); at least so many enemies have been killed in this room since it was set up; the room was entered at a named entry point; a named thing placed in this room is dead or open; the player's middle is above a height in this room; or all, any or none of a list of conditions. |
| `RoomEntry` | How the player arrives in a room | Which room, through which exit or station, and what the player carries in (speed, state). The room transition builds it; the room and the player read it. An arrival by no way in gives the place itself (`At`): a demonstration that begins in the middle of a room; or a way to find it in the room as it is set up, its terrain laid (`AtFoundBy`): this game's Spacetime Beam puts Samus at an open place picked at random. A passage that sets the room up and shows it before its enemies are set up says so (`EnemiesEnterLater`): what takes its turn among the enemies then enters when the passage brings it in (`Room.BringInEnemies`). |

**Hits carry several kinds.** One shot can be several things at once. A hit carries every kind that is true of it,
general and particular together: a charged beam that is ice, wave and plasma carries beam, plasma, ice, wave and
charged.

- What is hit holds a list of reactions, each for a set of kinds. The reaction that applies to a hit is the one
  whose kinds the hit all carries and that names the most of them. A thing with no matching reaction takes the
  hit's full damage.
- A reaction says:
  - how much of the damage is taken: none, a fraction, all, a multiple;
  - any status it puts the thing in (frozen, for one), and when: always, only in place of dying, or never;
  - whether the thing is briefly unhittable afterwards, and for how long: after taking the damage, and after
    being put in the status. An enemy's time counts on only on its turns, and the updates it is held still
    through, on which the player's side can hit it at all (`IsHitBy`): the cartridge's settling of hits passes
    over an enemy that ignores Samus, and its time stands meanwhile. An enemy of several parts whose time is one
    part's says when it runs (`Enemy.UnhittableTimeRuns`), as this game's Botwoon's runs only while his head is in
    reach, his body's segments taking shots all the while. A part that keeps a time of its own beside the enemy's
    counts it itself, on its turns and on the updates it is held still through (`Enemy.WhileHeldStill`), as this
    game's Mother Brain's head does; and a hit such a part takes no notice of is tried on the enemy's next part
    where the hit lands (`Room.DeliverHit`), so her body still stops a shot her head lets by;
  - whether the hit passes: it takes no notice of the thing, nothing is done to it, and what delivered the hit
    goes on unspent (`Reaction.Passes`, "passes" in data). Doing no damage is not that: such a hit is a dud or
    is absorbed, and is spent. This game's extractor writes a passing reaction for what the cartridge's enemy
    ignores and leaves unmarked: a power bomb, Samus's body as a weapon, the grapple's line, a plasma beam, and
    every shot on the face block and the Spark;
  - whether the thing swallows the hit: nothing is done to it and nothing is shown, and what delivered the hit is
    spent on it and gone (`Reaction.Swallows`, "swallows" in data; the answer is a dud that leaves nothing). The
    extractor writes it for the other shots of an enemy the cartridge's shots are ignored by: there a beam that is
    not plasma, a missile or a super missile is marked as collided and deleted, and the super missile shakes the room.
  - whether a hit that does the thing no harm only strikes it (`Reaction.Touches`, "touches" in data): it is done to
    as by any hit that harms it not, but nothing shows a dud, and the answer is `HitResult.Touched`: what delivered
    the hit goes on through it as through a thing it hurts, as a plasma beam's shot does, and anything else is gone
    with nothing of its own left behind. That is the cartridge's shot marked without an impact by an enemy's own
    reaction. The extractor writes it for the shootable shutter and the Kamer; this game's Metroid, Crocomire's own
    parts, Kraid's arm and foot, Spore Spawn's open core turning away a beam not charged, the Torizos' guarded poses,
    Yard's shell and the corpses of the Sidehopper and the Torizo answer so in their own code (#4704).
- What is hit may say, for a hit landing on a part of it, that what delivered it and would pass through stops on it
  (`IHittable.Stops`, given the part `Room.DeliverHit` says the hit landed on): a shot that goes on through what it
  hurts ends there as a shot that does not. This game's Norfair Ridley, Mother Brain and baby say so of a beam's
  hit, which is why a plasma beam does not pass them, and Kraid of whatever his mouth takes; a blast's hit still
  sweeps on.
- What is hit may say it is part of the room as its blocks are (`IHittable.IsOfTheRoom`): a shot whose hit lands
  on it is felt as terrain is, shaken and sounded (`terrain_sound`), not as a target. A door's cap, a gate and the
  glass tube say so; of the enemies, this game's eye door's eye does, as the cartridge's eye is its door's blocks,
  so a super missile striking it shakes the room as a wall does, and the crawlers let go.
- What is hit may turn the shot another way (`HitResult.TurnedBack`). It then says which way (`ITurnsShots`), and
  the player whose shot it is launches it anew that way from where it is (`Weapons.LaunchAnew`): at the speed the
  weapon gives a shot fired that way, in the picture and size of one, still the player's. A projectile of its
  own class that is no weapon's shot says itself what becomes of it (`Projectile.OnTurned`). No reaction in data
  turns a shot; what does decides it in its own class. This game's gold ninja pirate does, by the box of its
  picture the shot lands on (its poses name each box "plain", "vulnerable" or "armour"): a beam or missile that
  would do it no harm, and any on its armour, goes up and away when it was fired level and straight down otherwise.
- So a simple enemy needs one or two reactions ("beam: none", "plasma: all") and an awkward one lists the exact
  combination it treats specially. Nothing is computed from the parts.
- Barriers and blocks use the same hits: each lists the kinds it accepts and the amount each takes off.

This was checked against the old code's fifty-two enemy tables. Most are a reaction per general kind; two give a
combination a result its parts do not predict; a charged shot's result replaces the uncharged one's rather than
scaling it; and freezing has exactly the three "when" cases above. Matching the most specific reaction covers all
of them, where combining reactions by arithmetic does not.

**Conditions are data.** Nothing writes its own check of the game's state. Whether a barrier is sealed, whether a
placed thing is present, which settings a room uses, whether a trigger fires: each holds a `Condition`.

### Resources (beside what they describe)

Each is a set of values, and so comes from a data file for this game (section 8, "Values from files").

| Type | Describes | Holds |
| --- | --- | --- |
| `EnemyValues` | An enemy | Health, contact damage, its reactions to hits (`Reactions`), its `DropTable`. |
| `DropTable` | What something leaves behind | The chance of each `PickupType`, and of nothing. |
| `WeaponStats` | A weapon | The `Hit` it delivers, speed, cooldown, cost, how many may be live at once, and its projectile's settings. |
| `ItemType` | A permanent upgrade | What it grants, its message, its picture or the timeline that shows it, the sound of collecting it, and the fanfare played while its message shows and how long the message is held. |
| `PickupType` | A kind of drop | Which inventory amount it adds to, and how much. |
| `BlockType` | A reactive tile | Its rules (section 5). |
| `LiquidType` | A kind of liquid | How it slows movement, the ongoing damage it does, which equipment cancels each, and how it looks: the timeline of the strip drawn along its surface and that of the picture tiled under it, whether they brighten, darken or cover what is under them, and how far they move across each update where a room's liquid drifts. Liquids of one kind that are coloured differently are types of their own with one name. |
| `Area` | An area of the world as its map shows it | Its name, the fact that reveals its map, the cells of the map and the small picture each shows, which cells are secret and which have the cell above explored with them (`AreaCell.ExploresAbove`), the colour a cell's fill shows in once explored where it is not the sheet's own (`AreaCell.Fill`: Metroid: Zero Mission's red for a room whose heat burns, #4524, and its green for a secret, #4525, and the cartridge's own map blue for a cell fully underwater, #4541, laid over the cell's picture through a sheet of where each picture shows its fill), its markers (`AreaMarker`: a sign at a cell, one of the map's small pictures over the cell or a picture of its own at a place in the map's pixels, showing while its cell shows, only once its cell has been explored, or always; one with a picture of its own may change it once every one of a list of facts is held, as an item's mark changes from Metroid Fusion's circle to its dot once the items of its cell are taken, #3041; any may be hidden once a fact is held, as a locked door's icon is once the door is opened, #3032), and the sheets the pictures come from (`AreaSheet`), which each cell and marker names, so that a map made of rooms from several areas (`Area.Composed`) draws each in its own; a marker on an edge of its cell, as a half of a door is, says which (`AreaMarker.Edge`). This game's areas are VARIA's map (#3032), its tiles drawn from VARIA's own files, which the extractor carries. A room says which area it is in, which cell its top-left corner is and which cells are its own. It may give a second sheet for cells that show but are not explored and a third for the cell the player is in; without them such cells are the explored pictures, dimmed. It may give labels (`AreaLabel`): pictures of their own laid over the map at a place in its pixels, each showing while one fact is held and another is not. |
| `FrameTimeline` | A timed sequence gameplay follows | Ordered steps, each with a picture to show, how many updates it lasts, and optional named cues; and where it loops or ends. |
| `DemoRecording` | One title-screen demo | The room it plays in, the entry point the player starts at, and the actions held for each stretch of updates. An action is newly pressed when it is first held; a stretch may say otherwise ("pressed": one pressed again without being let go, or held and never pressed). A recording may end "holding" its last stretch for good. `RecordedInputSource` plays it, giving each update's input. |
| `PixelFont` | One font | A picture of its characters, each one cell of the same size, in the order the font lists them. The game definition names the font the game's words are drawn in (`FontFile`); anything with a font of its own names it in its data. |
| `GameText` | The game's words | Every message, menu label, narration line and credit, by name, per language; each file names its own language under `language`. A language's words know the words their places on the screens were laid out for (`GameText.Layout`, the game definition's `LayoutLanguage`): their own, or another language's they are built on. No word the game shows is written in its code (#4834): the Godot game's own screens' words are given by the extractor as the cartridge's are (`EngineAssetWriter.OwnWords.cs`). Where words have something written into them, a number or a file's name, the place is a placeholder in braces (`"PRESS L1 {seconds}"`), filled as they are asked for, so a language puts it where its words have it. |
| `GameDefinition` | The game the engine is running | The one thing the engine is pointed at: the first screen, the player's scene, the HUD, this game's lists (equipment and ammunition kinds, hit kinds, item types, bosses and story events, areas, music and sounds, input actions, options, extra game modes and session services) and its compatibility answers. Among its rules of play: the damage a hit brings to an enemy before the enemy's answer to it (`DamageToEnemies`, which every enemy's damage starts from, `Enemy.DamageOf`), what a rolled drop leaves (`DropLeft`), and the mode a new game begins in, for the session (`CreateModeForNewGame`). What the picture is shown through, asked every update (`FiltersPicture`; this game's is the filter the player's settings choose, `ShownSettings.Filter`), and what it keeps so as not to draw the same again when the rendering context is lost drawing it, just before the program starts again (`ContextLost`; this game's sets aside the preset whose filter was drawn, `UndrawablePresets`, #4934). The window it is shown in on a computer, its size and whether it fills the screen, asked every update by the game's own start alone, which sets the window as it changes (`DisplayWindow`, `GameLoop.WindowIsSettable`; this game's are the player's ASPECT RATIO, RESOLUTION and FULL SCREEN, settings of the player's, RESOLUTION's heights as wide as ASPECT RATIO makes them, each shape with its own list, #4643: 16X9, or 8X7, the cartridge's own picture whole at a whole scale from three to nine, which a 4X3 written before is read as, #4540; in full screen the game asks for a window as large as the screen it is on, at 16X9 the whole screen whatever its shape and at 8X7 the standard screen at the largest whole scale the screen holds (`PlayerSettings.FullScreenSize`, #4717, #4718), and the picture is the one a window of that size shows, at the largest whole scale the screen holds it, the rest padded, #4645; the window cannot be resized by hand, its size being the settings', #4508); a handheld's screen is the device's, and a renderer or a check sizes its window itself. F11 and Alt+Enter on a computer switch between filling the screen and a window (`SwitchFullScreen`, heard by the game's own start from the player's devices, `DeviceInputSource.WindowShortcut`, which takes the keys from play from their press until they are let go, #4920; this game's turns FULL SCREEN over and keeps it). The renderer it is drawn with on a computer, one the engine offers or none for the computer's own (`ChosenRenderer`, asked by the game's own start alone where `Renderer.AreChosen`: as it starts, when it starts again at once with a renderer newly chosen that it is not drawn with, and each update, the game drawn with one chosen then from its next start; this game's is the player's RENDERER, a setting of the player's, AUTO by default). The game a diagnostic run plays (`CreateDiagnosticGame`, the game started with `--diagnose`, `FrameTimes`; this game's is `DiagnosticGame`, no title, but every set of the title's demos straight through, a completed game's too, from the first, `DemoReel`) and when the run is over (`HasDiagnosed`; this game's, once the last demo has played out). Everything the engine knows about a particular game, it learns from this. Which messages it writes out rather than shows as pictures (`WritesMessage`; this game's item messages, `ItemMessages`). It makes the rooms (`CreateRoom`), from scenes the content library loads and keeps. |

**Drops follow need.** A `DropTable` is rolled with `GameRandom`, and what it offers depends on the player:

- A pickup the player has no use for (ammunition they are full of, or have no capacity for) is not offered, and its
  chance goes to the others in the way the table states.
- A table may favour a listed pickup while a listed inventory amount is below a threshold (energy, when the player
  is low).
- Both are rules of the engine's drop table, with their numbers in the game's data. A different game can leave
  them off.

### Core (`engine/core/`; `Escape` is this game's, in `game/escape/`)

| Type | Owns | Manages | Does not |
| --- | --- | --- | --- |
| `GameSession` | `Progress`, `GameRandom`, `GameClock`, `SoundRequests`, the current `Room`, the player, `Camera`, `ShownView`, the world's index and the game's `WorldLayout`, and any session-long service the `GameDefinition` adds | Building everything a play session needs from the `GameDefinition` and handing each object what it depends on. The view play goes by (`PlayView`: where enemies take their turns and how far shots go) is the camera's, or, where the definition lets play go by the display (`GameDefinition.PlaysByDisplay`, asked each time), the camera's widened to all the display shows. | Hold gameplay rules, or name anything of a particular game. |
| `SettingValues` | Named settings, a dictionary of names to written values | Reading a game's own settings: the session's (`GameSession.Settings`) are the options' (`Options.Settings`), one set kept on disk and shared by every saved game, which holds none (#4647): the home screen's options and those over play set the same values, and neither beginning a game nor loading a save changes any. A setting not set takes the default its reader gives; a value that cannot be read throws. The game names its settings and their defaults (`PlayerSettings`). | Know any setting's name or meaning. |
| `Renderer` | A rendering method and the graphics driver it runs on, as Godot names them | The renderers a computer's game offers (`Offered`: on Windows OpenGL, Direct3D 11 through ANGLE, Vulkan and Direct3D 12, all on Godot's Compatibility or Forward+ renderer; on Linux OpenGL and Vulkan), the one drawn with now, Godot's own fallbacks taken (`Running`), the computer's own when none is chosen (`ForMachine`: Vulkan on Windows with an AMD graphics card, whose OpenGL driver stalls as it compiles; otherwise Godot's choice), the one the game's own start had Godot start with as the run began (`StartedWith`), whether one chosen awaits the next start (`AwaitsStart`), starting the program again with the arguments it was started with, Godot's own options among them, read from the system's command line, which Godot's list of them leaves out (`StartAgain`), and having Godot start with one (`StartWith`): Godot picks its renderer as it starts, before any of the game runs, so the renderer is written among the settings Godot lays over the exported game's from beside the program, `override.cfg` (#4791), any others there left as they are; none takes it out. A renderer chosen is the one Godot starts with: Godot's own swap of OpenGL for ANGLE on the cards it lists is turned off. | Know which renderer a game chooses, or why. |
| `GameLoop` | The fixed order of phases, and which of them run this update | Advancing the game one update at a time. Groups of things (enemies, projectiles, room objects, the player) can be stopped while the rest run; the game says what stops what. On Android, where the game runs on our own engine, hearing that the rendering context was lost with everything in it (the rendering server's `context_lost`, docs/releases.md, #4934): Godot cannot make it again, so the game's definition is told (`GameDefinition.ContextLost`) and the program starts again. An exception no code catches, on any thread, is written whole to Godot's log with the thread it was thrown on as the process ends, once a process however many loops are made in it (#4813): .NET writes one on a thread other than Godot's calls only to standard error, which Android drops. | Know what any participant does inside its call. |
| `GamePicture`, `PictureFilter` (base) | The picture a session is drawn into (`GameLoop.Picture`, a viewport at the window's resolution) and what the window shows of it (`Shown`) | Being where everything of the game is drawn, the HUD and the menus too, and showing it in the window as it is or through a filter: the game's definition says every update which filter, if any (`GameDefinition.FiltersPicture`), and the session sets it (`GameSession.Picture`). A filter (`PictureFilter`) is given the picture, the game's size in pixels and the window's whole pixels to each of them, and draws them itself. The picture only shows a filter, and sets it aside when another takes its place; whatever made it keeps it and frees it, and a filter freed while shown leaves the picture, which lets it go at once and shows the game as it is until it is given another (#4724). Fitted to the window as the loop is (`Fit`); a picture never fitted, as in the engine's checks, is laid out as the window's canvas is and shown by nothing. How many pixels a thing is drawn across (`PixelsAround`) is its picture's. The picture is a viewport of its own, which the window gives no input: what shows it passes the window's keys and controller buttons on to what it holds, so that a line typed into in the game, as the page of mods asks for a search (#4859), takes them; the game's own controls read the window's input themselves. | Know what a filter draws. |
| `GameMode` (base) | Its own state and screen | One top-level state of the game. Exactly one is in control; each names what it hands over to. It says what of the sounds' own work each of its updates does: as the update begins, whether the music waiting gets its turn, and once it has played it, what closes it (the usual, unless the mode says otherwise). A mode laid over another hands control back through that mode's `TakeBack`, within the update that ends it: the mode beneath does then whatever of its own update it had left undone and says what is in control next. A mode beneath another plays, when the one over it says so, what of it goes on while covered (`StepBeneath`; nothing, unless it says otherwise). | Reach into another mode's state. |
| `Progress` | Every remembered fact, by name, plus the map explored and play time | Answering and recording "has this happened", and taking a fact back (`Forget`), as this game's tester's assists do to bring a boss back. The play time counts the updates of play, up to the most the `GameDefinition` says it counts (`MostPlayUpdates`; this game's stops at 99:59:59 and 59 updates, and what is timed by it stops with it), or without end when it says none. | Decide consequences. |
| `SaveFile` | The save slots; in each, the saved form of `Progress`, the player's `Inventory`, and where the player resumes; and, beside the slots, the record that the game has been completed and the slot last chosen (`ChosenSlot`, which is the session's `Slot`: the choice of saved game begins on it when the game is started again, as the cartridge's does) | Reading, writing, copying and clearing slots; keeping and dropping that record, which a game asks for what it shows only afterwards (this game's last set of demos). | Exist as live state during play. |
| `Options` | Which buttons stand for which control, which control each action is on, and the game's own settings (`Settings`), one set shared by every saved game (#4647) | Reading and writing them outside any save slot. A control is a button of the game's own controller, by name: an action is on one control (its own, of the action's name, unless the game puts it on another, `Controls`), and the player's keys and controller's buttons are bound to controls (`Bindings`). A control with no binding yet takes its standard buttons as the options are read: the game's where the game names some, for its own controls and for any of the engine's it puts elsewhere (this game puts the menus' confirming on the cartridge's A and cancelling on its B), or else the engine's. Which control an action is on is the player's, as the buttons are, the same whichever game is played: no save keeps controls, though the cartridge keeps its controller setting with each file (#4647). The options' page of buttons puts the row's action on the control whose button is pressed, swapping with the action that was there, and takes a button that stands for no control as the new button of the control the action is on. The file's layout has a version (`Version`): a file before the player's directions became controls (#4747) holds their standard buttons of then, read as unbound so they take the standard of now. | Change during an update. |
| `SoundRequests` | The session's `ISoundFlow` | Being where gameplay asks to hear something: a sound by name, on a named channel, with a `SoundPriority` (how readily it gives way when sounds are waiting), and, for a sound something in the room makes, that thing (`ISoundSource`: the enemies, shots, effects, pickups, remains, room objects and blocks are), which it is heard from and nothing of play reads, answered with a `SoundAdmission` (whether it was let in, and how many were waiting); a name may say its own priority after a colon ("enemy_cry:low"), as a sound named in a data file or a timeline's cue does when its priority is not the usual one, and is then asked with that; every sound to stop (the music plays on), as when the game is paused; music by name, with a wait. Answering whether sounds or music asked for are still waiting. Being where gameplay asks the player to feel something, as an explosion is felt in the hands: a `Rumble` (light or heavy, `RumbleStrength`, for so many updates, `RequestRumble`), its part `Rumbles` deciding which is felt, as two never are at once: one asked for while another is felt takes its place if it is harder, or as hard and longer than what is left of it, and is otherwise not felt. The game loop takes the rumble each update starts (`TakeRumble`) and has the player feel it on the source of their actions (`IInputSource.Feel`). | Play anything, or decide by itself what is let in or when it starts. |
| `ISoundFlow` | Whatever a game's way with sound keeps: what waits, and what is playing as gameplay sees it | Deciding how what is asked for comes to be heard (what a sound is heard from it hands on with the sound started, `AcceptedSound.From`, untouched): whether each sound is let in, how long it and the music wait, and on which update each starts; and what plays: the music, and the sound effects heard in it (`MusicSoundEffects`), which play with the music at the sounds' volume. A room set up to be played asks it for the room's music once its version is chosen and before anything of the room enters, so that music the room's things ask for as they enter comes after the room's own (`EnterRoom`; a plain flow asks for the version's music at once unless the version keeps what plays). The session opens every update with it before the mode in control plays (the music's turn) and closes every update with it after (the sounds' turns); the mode says, as its update begins, whether the music gets its turn (`GameMode.GivesMusicItsTurn`), and once it has played the update, what closes it: whether the music gets a turn there, and how many turns the sounds get (`SoundWorkAtClose`, a `ClosingSoundWork`; one turn of the sounds unless the mode says otherwise). The engine has none of its own: a game supplies its flow through `GameDefinition.CreateSoundFlow`, which is handed the game's content to read its data from. It is game state, moved on once an update. | Depend on a sound device, or play anything. |
| `ISessionService` | Nothing; it is what a session-long service of a game's is | Being begun again with the session; stepped once for each update of play, by the room as play's part of its update, once the view has followed the player and before the room's sequences play; saying, without changing anything, whether it wants a mode of its own in control (`WantsToTakeOver`), which play asks before the player's energy is settled; and making that mode at the update's end when play lets it (`TakesOver`). The `GameDefinition` makes them; anything asks the session for one by type. One with something to do before the room acts is an `IUpdateOpener` as well: the room calls it as each of its updates opens, before the player's input is read, whatever is stopped. One with something to do each time the room's liquid has moved is an `ILiquidWatcher`: the room calls it right after the liquid's move, wherever the liquid is moved. | Belong to a room. |
| `PlayTerms` | What may follow from one update of play: whether a player with no energy may begin to die, whether what they are may save them, whether the pause may be asked for, whether a session service may take play over, whether the update counts toward the play time | Nothing; `PlayingMode` reads it. Play in its own hands is on the usual terms, on which everything may; a mode that plays play beneath itself gives the terms it holds play to (`PlayingMode.PlayBeneath`) | Say what of the room is stopped (that is `Stopped`), or step anything. |
| `IRoomPlay` | Nothing; it is what plays a room and has a part of its own in the room's update | Being asked by the room at the two points of its update that are play's: once the view has followed the player, when the session's services play their update; and when a player with no energy is settled, for whether they may begin to die and whether they may be saved. `PlayingMode` is it; a room stepped by nothing else is given none | Step the room's own things. |
| `Escape` (this game's) | The escape countdown | Starting, counting, showing and ending the timed escape, and reporting that it is running. It plays, and shows, only on the updates Samus is in her own hands: held for a refill, dying, riding an elevator, putting on a suit or aboard her ship, it stands still and is not shown, unless whoever has her says it still shows, as Ceres's elevator does. A session service; when time is up it hands over to its time-up mode. | Know which room the player is in. |
| `ElevatorJourney` (this game's, `game/objects/elevator/`) | The elevator ride under way, and whether an elevator's door is armed | Outlasting the room a ride begins in: begun by the elevator left, turned into an arrival by the door's passage, ended by the elevator reached. A session service. Every elevator of a room reads the one ride, as the cartridge's do. | Move an elevator or Samus. |
| `SharedFadeCount` (this game's, `game/compatibility/`) | The count of steps the cartridge's gradual fades share | Saying when a fade completes: a door's fade out and in, the black-out of Samus's death, the time up's white-out, the fades of Kraid's backdrop and a Torizo's body each take their step by it, move it on, and put it back to nothing as they complete; none puts it back as it starts, but Kraid, whose room is drawn anew first. A fade begun after one that stopped part way so completes sooner (a Torizo's waking leaves the count at one). What a fade shows on the way is its own count of steps. A session service, begun again with each game; the giant Metroid's membrane holds still while it is past nothing. It is here because recordings can tell: when a death's black-out ends decides when the game over takes input. |
| `CeresDebrisCount` (this game's, `game/rooms/ceres/`) | The count the Ceres hall's falling pieces go by | Keeping it from room to room: the elevator shaft leaves each step of its turn, the hall waits for its first piece by what it finds and leaves the updates before its next, so a hall entered again goes on from there. It is the escape's `HarderShakeLeft` over again: a count the cartridge keeps where no one room owns it. | Know anything of the rooms but the two that leave it. |

`SaveData` is the saved form itself: what a slot's file holds, captured from a session and put back into one. It
can give what it remembers as `Progress` of its own, for showing a saved game without loading it. A game saved to
resume at an entry point records the fact that it has been saved there (`SaveData.SavedAtFact`), which is in the
save. A game whose world is not the authored one keeps its whole layout (`SaveData.Layout`, a `SavedLayout`), and
putting the save back gives the session that layout, or the authored world for a save that keeps none.

**The world's layout.** How the world of one game is put together is one value, `WorldLayout` (`engine/world/`):
where each exit leads (`LeadsTo`, an `ExitRef` by the room's scene and the exit's name, none for nowhere) and
what item type lies at each place an item lies, by the name it is remembered by (`ItemAt`), and where each room lies
on the maps (`PlaceOf`, a `RoomPlace`: the area whose map draws it, whose explored cells it marks and whose map
station reveals it, and the cell of its top-left corner there; #4886). It is a fixed fact of a game, a shared
definition that never changes while it is played. The rooms' scenes are its template: the world's `WorldIndex`, read
from every room of the game once (`GameDefinition.Rooms`) for a content library, holds every exit as authored
(`AuthoredExit`, which a game's own exit extends with what a passage needs of it before its room is made: this
game's `AuthoredDoor`, which also says where the door stands, the cell the randomizer's maps join it at), every item's authored type, every room's authored place and its shape on its map
(`ShapeOf`, `Room.MapCells`), and the room of every entry point (`RoomOfEntry`); it gives the authored world
(`Authored`) and makes any other (`Laid`), refusing one that leaves out or adds an exit, a place or a room. A world
whose rooms all lie on one map, its areas parts of the whole rather than maps apart, says where each area's map lies
on it (`JoinedAt`, #4928), and one whose rooms do not all take the cells of the map their scenes give them says which
they take (`Shapes`, #4956: Map Rando's rooms take their own screens alone, so its maps have other rooms where the
cartridge draws some a passage or a shaft besides; a save keeps them, `SavedLayout.Shapes`, as `RoomCells` writes
them). One on one map is a world of the randomizer's MAP with its doors between areas left as the map joins them,
which `JoinedMap` (`game/randomizer/`) finds from the doors joined across areas as the pool's maps were made; a save
keeps it (`SavedLayout.Joined`). What stands at an exit may be the layout's too (`Heads`, an `ExitHead` by the exit: the
barrier's data file, what its opening is remembered by, which both doors of a pair may share, and the fact that once
recorded leaves it plain; #4956): the room puts that up in place of the barriers its scene has there
(`RoomExit.HeadsOf`), held by no condition, and `AreaMaps` draws the door in its colour; a save keeps it
(`SavedLayout.Heads`). The session holds the game's
(`GameSession.Layout`, `UseLayout`): the authored world until a game says otherwise, a loaded game its file's, a
new game the one it is begun with, a demo the authored world; beginning again keeps it, as a death does. Play asks
the layout and never the scenes: a door's passage where it leads, an item what it is, a room where it lies
(`Room.Place`; `Room.Area` and `Room.MapCell` are the template). An exit with no region that leads nowhere is a way
in alone and is never entered. An exit that leads somewhere as authored and nowhere in the layout is walled up as
its room is set up (`Room`, `Terrain.WallUp`), as the owner set it out for a world laid out anew: its doorway takes
the tile above it, cloned down through it (one wider than it is tall takes the tile to its left, cloned across), its
head, a barrier whose corner lies within a tile of the doorway across it, is not there and its tiles are empty air
(`Terrain.ClearToAir`), and it is no exit of the room.

**The randomizer** (this game's, `game/randomizer/`) makes a new file's layout, once, as the file is begun: it is no
part of play, and play never knows a world was made by it. It is switched on by a mod, as a feature flag: the data file
`randomizer/randomizer.json` (`RandomizerSettings`), which the game's own assets hold none of and the Randomizer mod
(`Mods/randomizer/`) lays over them, with the logic beside it (`randomizer/logic.json`, `Logic`): every room as nodes
and the ways between them, each with what it requires (`Requirement`: an item of equipment, a technique the settings
count on, a flag of the world, an obstacle of the room, a capacity, energy, a runway), made from sm-json-data;
an item is taken only where its lock holds, as Map Rando takes it. The items the
cartridge's room states hold only under a state of the world (the Wrecked Ship's once Phantoon is defeated, the Final
Missile's and the Morph Ball Room's power bombs once Zebes is awake, the Pit Room's once Samus has the Morph Ball and
missiles) lie in every state in a randomizer game, as Map Rando's All Items Spawn patch has them in its default settings:
the rooms' scenes hold each under its own condition or the randomizer's fact (`StoryEvents.AllItemsSpawn`, recorded as a
randomizer game begins), the Morph Ball lies in every state as Map Rando and VARIA both have it, and their locks hold
(#4931). While the flag is there, a page after the difficulty (`RandomizerMode`) holds ITEMS,
a toggle, and ROOM RANDOMIZE, one choice of NONE, MAP and AREAS (`RoomRandomizing`, #4930: AREAS shuffles the very doors
MAP lays touching the rooms they lead to, so the two are not both had), each saying what it does as it is chosen;
START with nothing randomized begins the authored world, and with anything has
`WorldRandomizer` make one on a worker while the page waits: the rooms laid out on a map drawn from the pool
(`MapPool`, `randomizer/maps.json`: maps made ahead of time by the map maker, `tools/map-maker`, by Map Rando's rules,
each laying every room of Zebes on one map, every door joined to one of its kind facing it, the Toilet crossing one room,
the map parted into the six areas each with its landmark and one map station. Map Rando's own trained model chooses each
room: the map maker runs it on the graphics card, from its authors' files, which it fetches and this repository does not
hold (`tools/map-maker/ModelFiles.cs`). A world of MAP has Map Rando's doors (`DoorRules`, `DoorHeads`, #4956): the
cartridge's own caps go but for those that hold the bosses' rooms and a few more shut, and so many red, green and yellow
as the settings give (`doors`) are dealt to pairs of its doors, both of a pair alike, anew with each attempt. Whether a world on a map can be finished is judged as the world is made, not
ahead of time; the pool only grows within a version of the mod, each run adding new
maps after those it holds, and a new version may begin it anew; #4886), its escape timed as Map Rando times it (`EscapeTimes`,
`randomizer/escape.json`, Map Rando's timings written in this game's rooms: the
shortest way from Mother Brain to the ship, recorded as a fact of the game, `Escape.ZebesTimeFact`), the doors between areas shuffled (`AreaShuffle`, each door
between the areas of the world drawn joined anew to another of its kind facing the other way, the areas the settings
keep left as they are, two pairs trading partners while a player holding everything misses a room, a door they can
leave by taking one of a room not reached, since on a map MAP drew a pairing at random almost never reaches it all), the items
placed by a forward fill (`ItemFiller`), and the world proven finishable from where play begins (`Solver`, by
`Traversal`, which judges what a player holding what they hold reaches and can come back from, #4954). The randomizer's logic, fill, solver and
files (`Logic`, `Requirement`, `Traversal`, `Holdings`, `ItemFiller`, `Solver`, `Budget`, `RandomizerSettings`,
`EscapeTimes`, `MapPool`, `RoomRandomizing`) are a library of their own, `core/Rebirth.Randomizer`, without Godot, so
that the map maker, a .NET program, writes its maps as the game reads them: it reads its files from their text, an item by
what it gives (`ItemGrant`), and the game hands it its content's (`RandomizerFiles`, which also pictures a map's places
as the engine's). It tries again within the settings' attempts
and processor time, and says so on the page when it can make no world. A game whose world is made anew begins at the gunship with that world, with no opening and no Ceres (`GameLoad.OfNewGameAtGunship`, #4925), and keeps it in the file as its layout; one with nothing randomized begins with the opening (`Intro`). Its own random numbers are its own; it touches nothing of play.
`RoomVersion` is one set of a room's settings (its layout file, which of the layout's patches are in place, its music) with the `Condition` it applies under. A version may show none of its blocks to an ability that reveals by sight (`HidesBlocksFromSight`, asked through `Room.ShowsBlocksToSight`), as this game's scope shows none in the statues' room, the glass tunnel, and a room one of five bosses is in. A version may say the room is a boss's (`HasBoss`, asked through `Room.HasBoss`): one of the things it places is a boss, beaten or not, which this game's generator writes from the cartridge's own list and its Samus asks before her footsteps are heard. Its music is a piece by name, silence, or keeping whatever plays; for a game whose music comes in sets it also names the set its music is of (`MusicSet`, empty for none) and says whether it asks for the theme of whatever set is loaded (`MusicIsTheme`), both of which are for the game's flow of sound to read. A version may be chosen by the way the room is entered (`ConditionKind.EnteredAt`) to give a part of a room its own layout: Green Brinstar's main shaft, whose door at its foot leads into its own way down to the Etecoons, is played in a layout without the way down, and entered by the way down's ways in, in one without the shaft, each with the other filled with the level's solid black, and what stands in each is there only in its own (the generator's `LAYOUT_PARTS`, #4512). On the cartridge a door sits at the edge of the view and nothing past it is ever shown; a wider display shows only black or rock there, mended one reported door at a time (the owner's, 2026-12-04).

**The engine's modes.** The engine provides the modes any game has. This game adds title, attract demo, file
select, options, game over, time up, and one per cinematic.

| Mode | Does | Hands over to |
| --- | --- | --- |
| `PlayingMode` | Owns the room being played and steps it. A message asked for by the time the room's objects have played stops the update there (`Room.UpdateIsSuspended`): the message is shown at once, the sounds get no turn on that update, and the rest of it, the room's (the shots tried against the player and against one another, what a projectile and then an enemy leaves for the update's end, the view following the player, the session's services, the room's sequences, the settling of a player with no energy, its shaking, and what leaves and arrives, in that order) and play's own (play time, unless the update withheld what follows from the player's energy running out; a save asked for; the HUD; death; a service taking over; a message; the pause; an exit entered), is played on the update the message hands back, with the input the update began with. Another message waiting then opens as the first hands back, and the rest waits for it too. A message asked for later in the update is shown with nothing left to play. While a message covers play the room opens an update of its own only when the message says so, with nothing of the session's. Writes a save when one was asked for, recording first that the game has been saved at that place. What of the room waits while the rest runs is what the player holds still (`Player.Stops`: what the state they are in holds still, `PlayerState.Stops`, nothing unless the state says so, as Samus's X-ray scope and her refill from the reserves hold the enemies, every shot and pickup and the room itself still; and whatever a game's player holds still besides, through any state) and what the room's sequences do; a game's own play may say otherwise by overriding one method. It is said in groups (`Stopped`): the player, the enemies, the player's shots, what the enemies launch and leave (held, it neither moves nor counts on nor is shown, and still strikes the player and meets the player's shots unless the enemies are held too, as the cartridge's suspended enemy projectiles do), and the room in four: its objects and the terrain's own changes (`Objects`), its moving tiles and backdrops (`Animations`), its colour effects and what runs among them (`Colours`), and the rest of it, its liquid, its other effects, its sequences, the view and what its blocks and liquid do to the player (`Surroundings`). The cartridge holds those apart: its X-ray suspends the room's objects, its animated tiles, its colour effects and its enemies' projectiles, apart from holding time still. What is held is settled as the update begins; a state the player is asked into that holds something from that moment holds it for the rest of the update (`PlayerState.StopsAsItIsAsked`), and what the player lets go of as they are asked runs for the rest of it unless the room's sequences hold it, what played before them standing as it played, as the cartridge's X-ray teardown re-enables its projectiles, its room objects and its animated tiles within Samus's input, before they run that frame, and after its colour effects have. Something told now that can act only in a group's turns asks the room whether the update holds that group still (`Room.HoldsStill`). While the room waits the view does not drift by itself. It can be started in a room at a given `RoomEntry`. A room to be entered may be made ready ahead (`PrepareRoom`, a door's passage asking as it begins, #4938): made, and put in the tree hidden and still, its preparation then taken a step an update (`PrepareMore`, `Room.BeginPreparing`, `Room.PrepareNext`: its version chosen as things stand and its terrain loaded, its shadows built on a worker thread, `Terrain.LoadAhead`; then its backdrops' pictures, `Backdrop.LoadPictures`), so that no one update draws and lights a whole room; `ChangeRoom` to it takes it up and sets it up on the same update as ever, its setup doing what is left of that, settling its terrain (`Terrain.Settle`) and loading the terrain again where the version it chooses then is another. Nothing of play is read or changed ahead. As play changes rooms the C# objects the room left held are collected in the background (#4103, #4938). | The mode after death when the player has died; a `MessageBoxMode` when a message was asked for; the mode the game makes for the passage (`GameDefinition.CreateRoomTransition`) when the player entered an exit; the pause mode when pause is pressed in a state of the player's that lets it be asked for (`PlayerState.LetsPause`: any, unless the state says not, as one in which play is in other hands does; a knockback lets it, as this game's shinespark, crystal flash and Draygon's hold do, the cartridge refusing the pause only while her input is locked).  |
| `DoorTransitionMode` (this game's) | The passage through a `Door`, update for update as the cartridge makes it: the room being left fades out over fifteen updates while its enemies, and the effects left in it, go on; the view is brought square to a screen a pixel an update; the next room is set up (a door into another area exchanging the explored maps the cartridge keeps, `KeptExploredMaps`, unless it says it does not) and scrolls in, four pixels an update, while Samus is carried along the door's way at the door's own speed from her place within her screen; she is aligned and moved clear of the doorway; and the room fades in over fifteen updates while its enemies, their shots and its effects go on. Each update opens as an update of play does, with the random number alone, or with neither, as the old one does. A game supplies its own passage through `GameDefinition.CreateRoomTransition`; a room's parts are played for it by `Room.OpenUpdate` and `Room.StepForTransition`, and the player is brought in at a place with the view kept (`RoomEntry.At`, `KeepsView`). The room is set up without its enemies (`RoomEntry.EnemiesEnterLater`): the main loop's turn that follows the load, and the enemies' setting up after it, come at the pace the passage is given (`IRoomLoadPace`), which is the time the console took over the room. The game's own is at once, on the update the room is loaded; the host of a recorded movie gives the console's (`MovieGame`, with the movie check). The next room is begun on the door's first update and made ready a step an update while the room left waits for its sounds and fades out (`PlayingMode.PrepareRoom`, `PrepareMore`, #4938): a room entered drew and lit itself whole on the update it was loaded, 100 to 400 ms of one update. Through a door up or down she keeps her place across her screen, as on the cartridge; in a world of MAP, arriving through one of Map Rando's ten sand entries, that place is clamped into the range Map Rando gives the entry (`Randomizer.SandEntries`, from its `clamp_samus_position` and `sand_clamp.asm`), or through a sand fall joined to another room's she could arrive in rock beside the shaft, out of sight and stuck (#4948). | The same `PlayingMode`. |
| `MessageBoxMode` | Shows a message from `GameText`; one that asks yes or no gives the answer to whoever asked. It lies over the mode it was made over and hands back to it, or to a mode laid over that one that says so (`HandBackTo`, as this game's pause takes a message play opened beneath its darkening or its brightening): the mode beneath is told of every update the message plays (`GameMode.StepCovered`), so a fade of the whole screen goes on beneath the box. A message may come with a fanfare, after which the music there was comes back, when the session's flow of sound says (`ISoundFlow.AskFanfare`, `EndFanfare`: this game's by a count of its own), and may be held up a set time before it can be dismissed. The game names how its messages are shown (`GameDefinition.MessageBoxFile`, read as a `MessageBoxStyle`), and each is shown through a window that opens and closes about a line of the screen, written out where the game writes it (`GameDefinition.WritesMessage`, laid out by the style's `MessageLettering`, #4480 to #4500) and otherwise as the cartridge's box with its words laid over it (`MessageBoxStyle.Notice`, #4829); the window opens in the same steps whatever the message's height, each as much bigger as the message is taller than the style's full window: nothing shows for a set time, the window opens a step an update, the message is held, a plain message then goes at any action held and a question looks at the player's presses every so many updates (confirm answers with the choice showing, cancel answers no, the style's move actions show the other choice, with a sound the update after), the window closes a step an update, and after a set time more the mode beneath takes control back, playing then what it had left of its own update. Such a message does the sounds' work itself while it covers play: the music gets no turn as its updates open, and each of its updates closes with a turn of the music and one of the sounds, but for the update that shows a question's choice moved, which gives neither, and for the updates on which nothing shows before the window opens and after it has closed, each of which does what the style says of it (`MessagePauseUpdate`: the music's turn, the sounds' turns, and whether the room beneath opens an update). A style may have every sound asked to stop as a message is shown, unless the message opens as another hands back. A question may name what follows a yes (`MessageAfterYes`: a sound, a wait and a second message), after which the answer is given. | The mode it was laid over, once its window has closed. |
| `Cinematic` (base, `engine/ui/`) | Plays update by update until it says it is over. | The mode it names. |

- **Laid over, or replacing.** A mode says which mode it is laid over (`Keeps`). That mode stays on screen, is not
  stepped, and is told when control comes back (`Resume`). Any other hand-over ends the mode that finished, and
  everything it was laid over. The player lasts the session: one standing in a room that goes with a mode ended so
  is taken out of the room first (`Room.Teardown`), as on leaving any room, and goes on to whatever room comes
  next, as Samus does from Ceres to her landing; a player the session has already replaced goes with its room. A new mode may be handed to already laid over a mode that has not had control
  either, as this game's arrival is over the play its load made: each is put on screen and enters on that update,
  from the one at the bottom up, the mode handed to last. The session's first mode is put on screen the same way,
  with whatever it is laid over (this game's options menu over the picture its Lighting page shows, in a capture).
- **Play beneath another mode.** A mode laid over play that lets play go on beneath it for a while plays it by
  `PlayingMode.PlayBeneath`, one whole update at a time, on the terms it gives (`PlayTerms`): what it holds off
  for as long as it covers play. Whatever play hands over to on such an update takes control in place of the mode
  laid over, which is done with. This game's pause screen holds off death and the pause while it darkens and
  brightens the picture; its time up holds off death, the pause and the escape's own take-overs under its
  white-out; its departure from Ceres holds off those and the reserves too. A player saved by what they are on
  such an update takes the update from the mode laid over (`Room.EnergySettled`), which hands back to play. A
  mode laid over may take what play hands over to on its own last update as its game has it: this game's pause
  hands a time up begun as its darkening goes black to the time up's fade to black (`TimeUpMode.BeginAtBlackOut`)
  and a door to its passage with no elevator's wait, and as its brightening is done it hands back to play over a
  door or a time up, which play names again on its next update: the door at its end, the time up only on Zebes.
- **One thing follows from an update.** Where more than one thing would take play elsewhere on the same update,
  the order is: a save from having no energy, which takes the place of everything else the update began; a
  session service's mode; a message; an exit entered; the pause, which is not given on an update that entered an
  exit, nor where the game says the pause is not to be asked for (`GameDefinition.PauseMayBeAsked`: this game's
  not on Ceres, nor while a power bomb's blast is under way). A
  player with no energy does not begin to die on an update that is going elsewhere (a service wants control,
  the pause is asked for, an exit was entered): they are asked again on a later update, and the update that
  withheld it does not count toward the play time.
- **Asking, not reaching.** A room object does not start a mode. It asks the session: `RequestMessage` for a
  message, `RequestQuestion` for one answered yes or no (the answer comes back to whoever asked, after the sound, wait and
  second message the asker may name to follow a yes), `RequestSave`
  for a save, `RequestPause` for the pause screen once the messages asked for with it have been shown: it has control from the update after the one that asked for it, that update played out first, as a pause the player asks for has. A pause says
  who asked for it (`PauseAsker`: the player by their input, or something of the room, as a station), and the game's
  pause is told (`GameDefinition.CreatePauseMode`): this game's map station's pause darkens at the pace the screen's
  last fade left, where the player's sets its own. The mode in control takes the request and acts on it.
- **Energy gone.** A hit that takes the last of the player's energy is a hit like any other: they are knocked back,
  play the update on, can be hit again and can be given energy back. What follows from having none is settled
  once in each update, by the room, when its sequences have played (`Player.SettleEmptyEnergy`), on what whoever
  plays the room says may follow (`IRoomPlay.EmptyEnergyTerms`): the player is saved if what they are saves them
  (Samus's reserves, which forget an exit entered on the same update), and otherwise begins to die, unless the
  same update took them into an exit or play says the update leads elsewhere, when they play on with none and are
  asked again after. What was settled is the room's to tell (`Room.EnergySettled`: not gone, saved, dying or
  withheld). The room does not shake on the update a save or a death begins.
- **Death.** There is no death mode in the engine. A player who begins to die is in `DyingState`, in which they
  neither move of themselves nor act and time stands still for everything else; a throw that was carrying them
  goes on carrying them until the game playing the death ends it (`Player.EndThrow`), and the game's player is
  told what they were doing as they began to die (`Player.OnDying`). On that update `PlayingMode` hands to the
  mode the `GameDefinition` makes to play the death (`CreateDeathMode`), which is given the play it takes over
  from and says what comes after. This game's is `DeathMode`
  (`game/samus/`): a last update of play, everything but Samus going black over play that still goes on with
  time standing still (`PlayTerms`, which here also say the updates do not count toward the play time), a wait
  for the music's queue, then her death's pose, flash, breaking up and whiteout, which the mode counts itself
  and shows through `SamusVisual.ShowDying` and her death's colourings, the last black-out on the screen's
  darkness, and the game-over screen.
- **Where a game plugs in** is always the `GameDefinition`: the pause mode, the mode that plays a death, the first mode,
  how a room is made, the folders its words, sounds and music are in, how many save slots it has, its own actions,
  the controls they are on and the buttons those are bound to until the player chooses otherwise. The definition is abstract, and what a
  game must always say has no default of the engine's behind it: the first mode, the mode a new game begins in, the
  mode that plays a death, the passage between rooms, whether a pause may be asked, the session's services, the
  standard bindings and controls, whether a status lasts, whether remains leave their drop, and how the player's body moves. An
  engine default behind a member this game always answers was never reached, and is not kept (#3124, #3326).

**What is remembered.** A room forgets everything when it is left: enemies return, blocks regrow, barriers close.
The only things that survive are facts in `Progress`.

- Anything that must survive has a setting, "remembered as", holding a name. An item collected, a boss defeated, a
  barrier opened for good, a story event: each is a name in `Progress`.
- The name is given where the thing is placed. It is unique across the whole game, and the game is checked for
  duplicates and for a remembered thing with no name when it loads. The `GameDefinition` lists every room's scene;
  as the game loop starts, `RememberedNames` looks at everything placed in each and the game does not start if any
  name is shared or anything that must be remembered (an item, a boss encounter) has none. Every mistake is
  reported at once, with its room and its thing. A new kind of thing that must be remembered says so itself
  (`MustBeRemembered`).
- A thing asks `Progress` about its own name when its room is set up and sets itself up accordingly. Nothing else
  restores it.

**Why, and extending it.** These are the things with no body: values passed around, definitions, and the session's
bookkeeping. `HitKind`, `Condition` and "remembered as" exist for the same reason: each replaces a pile of
special-case code with one piece of data that many types read. A hit that needs a new consequence is a new
reaction, available to everything that takes hits. A new question about the game's state is a new `Condition`
choice, available to everything that holds a condition. A new kind of definition is a new resource here, holding
values only. If you find yourself writing `if` over the game's state inside a barrier, a room or a trigger, the
condition is missing a choice; add it there, not in the caller.

## 5. World (`engine/world/`; this game's rooms and own object kinds in `game/`)

### Room

A scene. One per room of the game.

- **Owns:** its `Terrain`, its placed enemies and room objects, its exits, zones and triggers, its `Liquid`,
  `RoomEffect`s and `Backdrop` if any, its `RoomSequence` if any, its music, its place on the map, its
  `CollisionWorld`, and the lists of live enemies, projectiles, pickups and effects.
- **Manages:** setting itself up when entered, placing the player from the `RoomEntry`, admitting and removing live
  things, deciding which enemies are active (one far enough outside the view of play does not update: the camera's, or, where play is not held to the cartridge's, all the display shows, `GameSession.PlayView`), marking the
  map cell the player is in as explored (unless something of the room has said its map is hidden, `Room.MapShown`,
  as Ridley does, whose room shows and explores none of it), starting an earthquake when something asks (a shake has a look, how far it throws, which way and what of the room, and a run, a
  length or none, and either may be changed apart from the other: `Room.Shake` gives both, `Room.ChangeShake` the look
  alone, `Room.RunShake` a length for the look the room has, none stilling it, `Room.RunShakeOn` no length, and
  `Room.KeepShakeOn` takes the length from what runs; `Room.SustainShake` keeps one going), putting itself on screen
  where the camera's view has it (thrown about by an earthquake, which does not throw the player about, nor the
  enemies: one that reaches what the enemies have launched starts the own shake of each enemy that took its turn
  over on every update it throws the room, for the game's `GameDefinition.ShakenEnemyShows`), and
  tearing itself down when left.
- **Steps, in this order:** the opening of the update: the liquid moves, each running sequence and then each live
  projectile with a part in the opening (`IOpeningStep`) plays it, and then the session services that open an
  update (`IUpdateOpener`) play theirs; the room's effects, all but those that step as the update ends
  (`RoomEffect.StepsAsUpdateEnds`, the shaking), and the liquid's pictures; the first part of the player's update; the
  player's own shots; the enemies, and as their pass ends the effects left to be seen (`Effect`); the rest of the player's
  update; triggers and exits; every other projectile, pickups and remains; room objects, the terrain and the backdrops.
  A message asked for by then is shown here, and the rest waits for it: the enemies' shots tried against the player, and
  the player's shots against the enemies'; what a projectile and then an enemy has left for the end (`IClosingStep`); the
  sequences that play before the view, the view following the player, the session's services, and the other sequences; the
  settling of a player with no energy; the shaking; and what leaves and arrives. `Room.Step` and `Room.Finish` are the
  order itself.
- **Its liquid** may lie below the room all through (`Liquid.LiesBelowRoom`): nothing is ever under it and it is
  drawn nowhere, but it moves, and what watches a liquid's moves is told. This game's rooms with lava's or acid's
  effect and no level have one, because the cartridge stirs its random number in them as in any lava room.
- **Its liquid** may set off for its other level by itself as the room is set up (`Liquid.SetsOffAtOnce`), after
  its wait: its moves begin with the room's, through the passage into it too, as this game's rising lava's do.
- **Its liquid** may be held back from the player (`Liquid.HeldBack`): it is there, moves and is drawn, and the
  player moves as though it were not, until something of the room lets it in (`Liquid.LetIn`). This game's water
  behind Maridia's glass tube is let in by the tube, as it breaks or as it finds itself broken; the other room
  whose water is held back has nothing that lets it in.
- **Has the view follow the player** each update in the ordinary way, unless the player says the view follows them
  slowly (`Player.ViewFollowsSlowly`, a `SlowFollowing`: so many pixels an update toward keeping them within a part
  of the view). The state they are in says so (`PlayerState.ViewFollowsSlowly`), as this game's fast swing on the
  grapple beam does; a game's player may say so beside it, as this game's Samus does while her line swings her fast
  in another pose.
- **Where play begins in it:** at an exit, at anything with a place, or at an `EntryPoint`, a place that is
  nothing else, which may say where the view is put when play begins there (this game's save points, elevators
  and landings put it where the cartridge's table of them does, keeping the parts of a pixel the view had);
  otherwise the view is put about the player.
- **Draws at set depths** (`RoomDepth`), from the back: the colour shown wherever nothing of the room is drawn
  (a layout may give one as its "backdrop"; the terrain spreads it behind everything, and it changes colour with
  the tiles); the backdrop; what lies behind the room; the room's mid-ground (its open tiles with pictures, walls the
  player walks in front of: `TerrainLayer`, the mid-ground); the room's
  wall tiles (what is solid, slopes and blocks: `TerrainLayer`, the wall); the room's air, where a lamp's beam shows (`AirLight`); what a thing shows behind everything
  standing in the room (a larva circling behind the player, a shot told to go behind); what stands far behind;
  everything in the room, in the order it stands there; what stands just behind the player; the player, whom the
  room gives a depth of their own as it takes them in (`Player`), so nothing is in front of them or behind them by
  when it came into the room; what the player passes behind (`InFrontOfThings`, as a Ceres door's shutter); what is
  frontmost; what is launched and left in play (`Launched`: shots, and what a shot or a death leaves),
  in front of all of those; a weapon's blast, drawn in depth or as its picture (`Blasts`, where what stands topmost
  lies), over every tile, those in front of the room's things too, so that a burst at a door is not cut by its shell
  (#3999) nor one at a wall by the wall (#4804), and under what lies in front of the room,
  which the cartridge draws over its bursts (a Draygon cannon's shield flashing as a missile strikes it, #4650);
  a pickup, which lies in front of every tile of the room so that nothing of the room
  hides it (`InFrontOfRoom`, #3480); and, for something launched that is told to lie behind, behind all of those that stand
  behind (`BehindAllThings`);
  the part of
  the backdrop's picture that lies in front of what stands in the room (`BackdropInFront`: a backdrop's picture may
  have that part beside it as a tile's may, the backdrop makes a `BackdropFront` and draws it again there, and so
  it covers the room's things and the tiles behind them, as the cartridge's background does where its blocks are
  drawn in front); the part of
  the tiles that lies in front
  of what stands in the room (`TerrainLayer`, the foreground, which the terrain makes and draws: a tile's picture may have that
  part beside it, and it is drawn again over the room's things); what a thing puts in front of every tile; the liquid;
  the overlays; and, over all that is seen of the room, its fog and covers too, what changes how the whole room is seen
  (`OverRoom`: the X-ray scope's grey taken from the room outside its cone, an overlay of its own, #4652). A player's scope that sees through the room hides its
  backdrops, all but a turning floor (`TurningFloor`, #4688), while it looks (`Room.ShowBackdrops`), as the cartridge's X-ray shows what it reveals in place of the
  room's background. A thing has the depth of the room's things unless it takes another of these, as Kraid's
  head, once it shows a pose, lies over what is launched and behind the tiles' front, and his small body behind the
  room's tiles. No thing picks a depth of its own outside them. A backdrop's depth is given
  by its room as the room sets it up: a backdrop shown by a screen with no room (the title's floor, the opening's
  flight, Ceres's destruction, the ending) has none, and is drawn in its place among that screen's own things.
- **Does not:** contain any enemy's or object's behaviour, or carry state to the next room. What crosses an exit is
  carried by the room transition, explicitly.

**One room, several versions.** A room can differ by what has happened: a world asleep or awake, a ship powered or
dead, a boss alive or beaten. It is still one scene.

- Anything placed in a room may have a "present when" `Condition`. When the room is set up, a thing whose condition
  is false is not there.
- The room's own settings (music, tile layout, liquid, effects, backdrop) are an ordered list of versions, each with
  a `Condition`; the first whose condition is true is used, and the last has none.
- There is never a second scene for the same room.

**A room's place on the map.** A room's settings say which `Area` it is in, which cell its top-left corner is, and
which cells of the map are its own (`MapCells`: those it is drawn in, which the room generator works out from the
map and the room's layout, a cell within several rooms' rectangles going to the room most open there, one within
none to the nearest room beside it). Where it lies in play is the world's layout's (`Room.Place`). The room turns the
player's position into a cell of its place; `Progress` records it; `MapView` draws it. This game reads every map
through `AreaMaps` (`game/maps/`): the area files as they are for the authored world, and for any other each area's
map made of the pieces of the rooms the layout puts on it, each room's own cells as its own area's file draws them,
in that area's sheets (`AreaSheet`, `Area.Composed`), with the markers on them and the labels nearest them; a half of
a door the layout walls up comes off (`AreaMarker.Edge`) and its gap in the cell's wall is drawn closed (`AreaCell.Walled`,
the wall's pixel before the gap drawn over it where the area file says a way's gap lies, `AreaSheet.Doorway`, #4933), and a label that names the area a way leads to names where
it leads now, or is not drawn. A save station's map (`SaveMapMode`) shows the area the station's room lies in, the
station where its room lies. Where the world lies on one map (`WorldLayout.JoinedAt`), the pause screen and the HUD
show that one map (`AreaMaps.Shown`, `ShownCell`): every area's map joined where it lies (`Area.Joined`), without the
labels that name an area a way leads to, each area's share a part (`AreaPart`) whose cells progress keeps explored as
its own area's map has them and whose map station reveals them; a map of one area is one part of its own, so every
map asks its parts alike (`Area.PartAt`). The save stations' map and the cartridge's kept explored maps keep each
area's own.

### Terrain and blocks

- `Terrain` is the room's tile grid. It owns every tile's collision kind, the live state of every block, and the
  drawing of its tiles, including tiles that animate.
- The tile layout is an asset. A room names its layout; `Terrain` loads it, in the editor and in the game. A room
  scene never stores its tiles.
- A plain tile is data: empty, solid, or a slope with a height per pixel column: the pixels of the column that are
  solid, counted up from the tile's bottom, or down from its top for a ceiling. A column of none has its surface on
  the tile's far edge, and a move that would end exactly on that edge rests there; a column of fewer than none has
  its surface that many pixels beyond the tile, and nothing comes to rest in it: the cartridge's steep shapes have
  such columns, and a rise under one goes on where a column of none would stop it. A slope may let only a share of a
  move along it through (`share`, in 256ths): the player's movement takes it off a move across a floor's slope, and
  the surface crawl goes along a floor's or a ceiling's by that share of its speed. A slope may say
  that it holds things up by their middle (`"holds": "middle"`): to a mover that treats slopes so
  (`SlopeTreatment.ClimbUnderMiddle`, which the player's body does; a mover may instead take such a slope for a whole
  wall to its move across, `WallMiddleHeld`, as this game's Oum does) only the middle column of the body meets it, so
  the body's edges pass into it and the mover stands where its surface is under their middle, and such a mover
  climbs only slopes of that kind; a slope that does not say so is a step or a wall and meets the whole body. To
  everything else a slope is solid along its surface, whichever kind it is; but what is asked about by where it
  lies may take a slope that does not hold by the middle for solid all through its tile
  (`SlopeTreatment.WholeUnlessMiddleHeld`), as this game's thrown bombs do, which meet the room by their middle
  point alone.
- A **block** is a reactive piece of terrain, as many tiles wide and high as its layout says (the cartridge's
  own are one or two each way, and the wall the animals leave by in the escape is three high), placed as one unit
  with a `BlockType`. It is not a node. `Terrain` owns whether each block is intact, broken, hidden or regrowing.
- A `BlockType` may say that it stays solid once broken (only what it shows changes, and nothing strikes it again), may
  give a picture for each of its tiles at a step of its breaking, and records its fact on the update after the last
  picture of its breaking has shown (at once where it has none): this game's wall the animals leave by in the escape is
  all three, as the cartridge's goes on standing while it cracks and the animals are free only once it has.
- A `BlockType` is a combination of these rules and nothing else. The rules are the engine's; the hit kinds, powers
  and abilities a block type names are the game's:

| Rule | Choices |
| --- | --- |
| Solid or passable | Solid; passable. |
| Broken by | Nothing; a `Hit` carrying a listed kind; being stood on (crumble). One a hit breaks stands in the way until the terrain's own step, after the player has moved: a shot or a burst that struck it earlier in the update has not opened it to that update's moves, as the cartridge's struck block is solid until its block handler's turn. What the player's body breaks by moving into it opens at once (`Terrain.TakeHit`, `atOnce`). |
| After breaking | Gone until the room is next set up; regrows after a set time, whatever stands in its space by then. |
| Remembered | Nothing; or a fact recorded as it breaks (`records`), for a wall whose breaking the game goes on by: the wall the animals leave by in the escape records that they have. |
| Hidden until | Never hidden; hit by a listed kind; seen by a revealing ability, which shows it for what it is only for as long as it sees it. A block with a picture of its own for what it is starts hidden whether or not anything reveals it, and shows that picture once it has broken and come back, unless its type says it hides again. |
| How it looks | The pictures of the tiles it lies on; a picture of its own once revealed, or one for each of its tiles; a timeline of pictures from the moment it breaks; a timeline of pictures up to the moment it comes back. |
| Heard | Nothing; a sound as it breaks; a sound of its own for a hit of a listed kind that breaks it (a block one weapon breaks silently and another with a crumble). |
| On contact (with the player: a block they are in at their feet, their middle or their head, down the middle column of their body, whichever of the three the game counts for a body lying as theirs does (`IBodyReadings`, from the `GameDefinition`; the engine has no reading of its own), or a solid one that was the first to stop a move of their body on that update; one beside that column or only lain against is not in contact) | Nothing; hurts, by a hit that is not repeated while its victim is still safe from the last (spike), by ongoing damage, or both, and may spare a player whose body is an attack on that update (`spares_body_powers`, this game's spike air), and may hurt only under a rule of the game, which the player's game says holds or not (`hurts_only_under`, `Player.HoldsRule`: this game's heavy spikes of the Wrecked Ship without power, where a physics profile switches the rule on); carries sideways, always or only what is not rising or falling (conveyor); pulls down (sand), and may hold up what has its feet in it as ground does (a fall whose move leaves the player's feet in it has landed there, the move kept), stop outright the bearer of a body power it names, who then moves down into it not at all unless on the way up, whose tries down into it while falling (a taller body's fitting among them) go nowhere, and whose tries across into it while falling (a spin's wall check) meet it as a wall right beside them (`BlockType.StopsBodyPowers`, as sand's surface stops a Samus whose body is the Speed Booster's weapon, who runs over it), or end the speed up and down of whoever's move reaches it, whichever way the move went and across too, without holding them up (`BlockType.StopsVerticalSpeed`, as the sand beneath the surface does, at once as the move is made, and with it the gravity of the rest of that update (`Player.GravityNow`, which a movement of a game's own that gathers speed by gravity reads, as this game's diagonal shinespark does), leaving them heading up or down as they were: who is in it is in the air and goes down by its pull alone), pull harder what rises or falls in it (and a bouncing low form goes by its pull alone, from rest, and a pixel
further, as the cartridge's ball does: `Player.MoveByGivenAlone`), give the most a player standing still is pressed into it on an update (`BlockType.StandingLimit`: who stands still is taken down by the pull and one pixel more, held to that limit where the press would leave their feet in such a block, so this game's Samus sinks a little at a time through sand's surface and faster once her feet are under it), cap how fast it lets anything rise, take away momentum (and the dash's speed, and of the speed across all but the part
of a pixel below a half, as the cartridge's quicksand surface does), and be eased by equipment (quicksand); the blocks the player is in (never a solid one, which acts only on whoever meets it, as the cartridge's look at the blocks Samus is in answers only air kinds) are settled as their update begins: the hardest hit of those that hurt lands then, before they attack and before the enemies act, so that what touches them later in the update finds them safe, and their ongoing damage is taken with the update's, once they have moved; what an enemy that carries or pushes them gives them to move by in its turn (`Enemy.ShiftPlayer`, `Player.MoveFromOutside`) joins it, while their own move of the update is still to come, each way it gives taking the place of what was given that way before (one extra move each way, the last to give it deciding), and moves them at once at any other time; taken upward so, one pressed to the ground goes up by as much and stands as they stood; one move across, their own speed and what is given them together, goes no more whole pixels than the player's data says (`Player.MostWholeAcross`), its part of a pixel kept; what those blocks give them to move by is noted as their update begins (by the body the form just published gives them, before they attack and before the enemies act, and not while their state holds the room still) and is part of that update's own movement: a carry is added to their move across and a pull to their move down as each is made, one pressed to the ground goes down by the pull in place of the press, and what their state made no move of is moved by itself once they have moved, so that the game's player is told of one move each way (`Player.OnBodyMoved`), as a shot of this game's Samus inherits it; can be latched onto; can be latched onto once and then breaks, when it is let go of or a set time after it was first latched onto. |

- A block is drawn at every tile it covers, and its type's pictures are the same at each. A type's pictures may
  name the room's set of graphics by its placeholder, so one type serves every set.
- `Terrain` says whether the tile at a point draws a picture now (`ShowsTileAt`): scenery, as against open space,
  where a block broken away shows none. This game's escape asks it, whose blasts out of doors go off only over
  scenery.
- `Terrain` hands the room the sounds of the blocks that broke each update, one for each block in the order they
  broke, and the room asks for each: several blocks broken together ask several times.
- An open tile may continue another (`TileDefinition.Continues`), as the cartridge's extension cells do, and is then
  met as the tile it continues: `Terrain` gives the places of the tiles continuing any within an area
  (`ContinuingInto`), and a `Trigger` standing on that tile is touched over them too (the Crab Hole's hole, whose
  scroll triggers stand on its right tile only), as what stands over that tile as part of the room stands over them:
  Mother Brain's glass, whose first pane is one block and the rest of the pane the room's extension cells (#4656).
- `Terrain` does not know the player, enemies or weapons by name. It is told "this rectangle touched you" or "this
  `Hit` landed here" and answers from the block's rules. The player's body breaking a block is a `Hit` like any
  other (section 6, "The body as a weapon").

**Tiles that move as they are looked at.** A layout's tile may name several pictures and how long each shows:
lava's surface, spikes, a treadmill. That changes only what is drawn. A tile may also name the picture it shows, or that it shows nothing, to a revealing ability: a wall that is air shows as nothing to the X-ray scope. An open tile seen as nothing keeps its picture where that is the room's background (the face of Spore Spawn's room, the owner's, 2026-12-01), and is seen as nothing where the room shows the same picture on something solid, a solid tile, a slope or a block: a false wall, the blocks the X-ray scope's room has Samus roll through (#4514). What sight sees of a tile or a hidden block (`Terrain.PictureSeenAt`) is not shown in the terrain itself: the scope draws it (`Terrain.DrawSeen`) clipped to its cone, to the pixel, as the cartridge shows its X-ray layer through a window shaped as the beam, so part of a block in the beam shows and a block the beam has left shows nothing (#4404): nothing seen is kept, so nothing is left shown once the cone has gone, whatever holds the room still (#4063).

**Terrain shown shifted.** `Terrain` can be shown a few pixels from where it is, for a wall that rattles; that
changes nothing about where it is.

**Terrain that changes.** A layout file may hold named patches: a rectangle of tiles to put in place of what is
there. Anything may tell `Terrain` to apply a patch or take it back by name, and may ask whether the layout has
one of a name: a boss dropping the ceiling, a sequence opening a wall, a bridge giving way, a statue's feet
breaking through one block after another (a patch for each block that can be broken). Nothing edits tiles one at a time, and nothing but `Terrain` holds
tile data. A patch applied for good is remembered like anything else. The terrain's patches can be read by name (`Terrain.Patches`), for play begun in a room under way, which applies those it finds applied.

**Terrain that changes over some updates.** A change that plays out, such as a wall crumbling through several
pictures before it is gone, is a `PatchSequence`: named patches applied one after another, each standing its own
number of updates, with a sound a step may ask for; a step may take a patch back as well as, or in place of,
applying one, so a change set off in an enemy's turn that the cartridge shows at the terrain's own turn (Phantoon's
door drawn shut for his fight) is a sequence of one step; one that only applies a patch a thing has by name is
made in code (`PatchSequence.Applying`), as Mother Brain's changes to her room are, each a room object of hers on the
cartridge that changes the room once Samus has moved. It is data of whatever sets it off, which hands it to the room
to play; the room steps it once an update until it is over, so it outlasts a boss that is gone before its wall has
finished falling. The patch that is left is the one a room that begins after the change is given.

### RoomObject (base)

A placed, interactive fixture of a room that is not an enemy. One folder per kind: `engine/world/objects/<name>/`
for a kind any game would use, `game/objects/<name>/` for one only this game has.

- **Owns:** its position, its colliders, its own state machine, its visuals, its settings.
- **Manages:** its own reaction to the player, to hits and to `Progress`.
- **Does not:** act on its own as an enemy does, or change another object's or the room's state except through
  their methods.
- **Its turn:** with the room's objects, after the player and the projectiles. A kind that says it acts with the
  enemies (`ActsWithEnemies`) takes its turn among them instead, in the order all joined the room: before the
  player moves, held still when the enemies are, and on the updates of a passage between rooms on which the
  enemies take their turns. A thing the player's movement must find already moved, as an elevator, is such a kind;
  and any object does where its placing says so (`TurnsWithEnemies`), and may take that turn only while it lies within
  the window the enemies take theirs in (`TurnsOnlyInView`, `TurnHalfWidth`), as this game's steam vents and gunship
  do, which the cartridge does not play out of view; the rooms say `TurnsWithEnemies` for everything
  the cartridge steps as an enemy: the gunship, Ceres's doors and steam, the animals, the morph ball's eye, the
  Rinka sources. The other way about, an enemy whose kind says it acts with the room's objects
  (`Enemy.ActsWithObjects`) takes its whole turn after them, wherever the view is, and none in the enemies' pass:
  what takes hits and acts as an enemy but was a fitting of the cartridge's room, as an eye door's eye. An
  enemy's hits are settled in its turn before it acts, unless its kind says they are settled after
  (`Enemy.SettlesHitsAfterActing`), once it has acted and its timeline has moved on: one whose part that touches was
  an enemy of the cartridge's own, placed after the one that shapes it, as this game's Hibashi, whose flame's
  eruption sets the unseen part's box on the update that part then touches with it.

What the player does to an object is found as the room's objects are about to take their turns, whether or not
they are held still (`RoomObject.MeetPlayer`, `OnMeetPlayer`), as the cartridge's blocks find her touch in her
movement at once; what follows waits for the object's own turn. An item touched is collected on its next turn,
wherever she is by then; a station run against that asks nothing first takes hold of her as her run meets it, and
begins its work on its turn: under G-Mode, its turns never come, and she stays held.

| Kind | Manages | Settings |
| --- | --- | --- |
| `Barrier` | A solid object with health that only certain damage wears down, or that opens when told to. | Below. |
| `Item` | Granting its `ItemType` when the player touches it (`Player.Reaches`: their body lies in it, or a move of their body on that update was tried into it though something beside it stopped them short, as when they run against the block an item stands on), recording it in `Progress`, showing its message. While something covers it, it is neither seen nor touched, and on the update it is uncovered its looks start again from the first. Its pickup ends as its message closes, on the update it was touched (it is an `IFinishesAfterMessages`: the room calls what asked, as the update goes on after its objects, once every message asked for by then has been shown). The player is told at both ends (`Player.OnItemCollected`, `OnItemPickupEnded`: this game's Samus clears her charge and shows a new beam's colours at the first and begins putting a suit on at the second). As it ends the item tells what its scene names (`Tells`, `TellsWhat`: the Speed Booster's room sets its lava rising so), shows nothing for one update and leaves the room on the next. | `ItemType`; remembered as; what it tells as its pickup ends. |
| `Station` | Holding the player while it works, then granting or recording the result. The effect it leaves as it starts to work may hold one of the room's places (`WorkingEffectHoldsPlace`), and is then not left where none is free: this game's save station's electricity does, as the cartridge's is one of the enemies' shots. The sound of its finishing may come a set number of updates after it, and for a set number of updates after finishing it takes no one, until it is back at rest. The picture it shows as the room is set up stands through its first update there, its display moving on from the update after; and one with no look for working keeps its display at rest running unbroken through its work. One that pauses the game afterwards keeps hold of the player through that pause: whoever asks for a pause may say what is done as it ends (`GameSession.RequestPause`), and the mode that was the pause says when (`GameSession.EndPause`). A player a pause has let go of while the station worked, as this game's pause does whoever a station holds, is not taken from what they then do as the work ends; the work goes on without them. One that is run against takes a player who moved through the update as one who has run into a wall (`Player.MovedAgainstWall`, which the game answers: in the wall-stop pose, for Samus, which is the update after the wall stopped her), facing it and against it, whether or not a direction is still held. | What it does: save (and the entry point a game saved there resumes at), the save made as its work begins, as the cartridge writes it as its question is answered; reveal the area's map; refill listed inventory amounts. How it is used: by standing in it (one who stood in it plainly, aiming ahead as they moved, `Player.AimAsUpdateBegan`, is taken on the update after, as the cartridge's station takes the touch of its floor on its next update; it moves the whole of their place across to its middle, keeping what they had of a pixel, and turns them to face out, `Player.TurnToFaceOut`; used or refused, it waits for the room to be entered anew, as it does when the game resumed at it), or by running against either side of it, facing it and aiming ahead (it is then solid over its own area, by the solid collider of its scene), which holds them as they stood against it, over what they were doing (`Player.UseStation`, `overWhatTheyDo`), so that they go on in it as they are let go. A question it asks first, whose yes takes hold of the player and begins the work as the question hands back, within the update that asked; the message it shows when done, how long that is held, and whether the game then pauses on its pause screen; how it looks at rest, at work, and at rest once it has nothing more to do (a map station whose area's map is revealed, which cannot be used again); an effect it leaves as it starts, which may be another for its right side; and its sounds. A refill station does nothing for a player who is full. A station of the game may do something with the player it has taken before it asks (`PreludeFor`, an `IStationPrelude`): one who stands in it is held first, its first update is played on the update it took them, and it asks on the update it is done; a no then lets them go, and a yes begins the work without taking hold of them again. This game's save station (`SaveStation`) refills Samus so in hard mode. |
| `Spawner` | Producing enemies at a place by a rule; its first is there as the room is set up, among the room's enemies from its first update, as enemies placed in the room are (this game's Rinka sources: the cartridge's Rinkas are enemies of the room's own). | What it spawns; how often; how many at once. |
| `Hazard` | Hitting the player on contact, without being killable. Its touch is an enemy's: a player whose body is an attack (a body power at work) is not hit by it, and it takes nothing. Its data's timeline shows it at rest; one whose reach changes as it is shown says so by cues ("area:left:top:width:height", "safe"). | The `Hit` it does, and whether its contact is a hit even when it does no damage; the most updates it waits, by chance, before it first appears. |
| `BossEncounter` | Starting the boss and recording the defeat in `Progress`. It asks for no music: the music of a fight and of its end is the boss's own to ask for, as each of the cartridge's bosses asks its own. | Which boss; remembered as. |
| `Creature` | A harmless animal that moves by its own behaviour and cannot be hurt. The base shows the timelines its data names, passes it their cues, and moves it through terrain. | — |
| `Gunship` (this game's) | Landing, taking off, saving and refilling. Its question of saving, answered yes, is followed by the sound of saving, a wait and its message of having saved before its hatch opens again. | — |

Every kind here is the engine's except `Gunship`.

**Barriers and exits.** A door is two separate things, and neither knows about the other.

- This game's exits are `Door`s (`game/rooms/doors/`): a `RoomExit` that also says, each of its own side alone, the way Samus travels leaving by it, how far she is moved on each update of the scroll as she arrives through it, whether its room's tiles show through the scroll, and whether leaving by it into another area exchanges the explored maps the cartridge keeps. A passage reads the door left as it stands and the door arrived at as the world's index gives it (`AuthoredDoor`), so any door may lead to any other the world's layout joins it to: the screen the view comes to rest on is the one Samus arrives in, and the scroll shows tiles only when both doors do. Every door of this game is passed by the door's own passage. An elevator's door is passed as any other: entered while an elevator's door is armed, the passage first lets a ride down go on for its wait, and as it sets the next room up it turns a ride that was leaving into one arriving.
- A `RoomExit` is a region at the edge of a room. When the player enters it, play asks the game for the mode that
  takes them through (`GameDefinition.CreateRoomTransition`). Its settings are the room and exit it leads to and
  where the player arrives, as authored: play asks the session's layout where it leads (`WorldLayout.LeadsTo`), and
  only the world's index reads what is authored. One with no region and leading nowhere is a way in alone, the
  place a passage from another room arrives at, as the foot of this game's sand falls is. Every way out of a room is one, whether or not anything stands in front of it.
  The engine has no change of rooms of its own. The split this section is about is between what stands in the way
  (a `Barrier`) and the way out (a `RoomExit`); it does not need the engine to carry a passage, and how a game
  passes between its rooms is that game's own look and timing. The engine once had a plain fade
  (`RoomTransitionMode`, with a style on the exit and a length on the definition); every way out of this game is a
  `Door` with its own passage, so nothing reached it but the engine's own checks, and it was removed (#3124). The exit a player
  arrived at takes no one until they have been in control and clear of it once, so that a player something brings
  in through it is not taken straight back.
- A `Barrier` is a solid object with health that only certain damage wears down. It stands wherever something must
  be got through. It knows nothing about exits. Told something (`ITriggerTarget.Triggered`: open, close, toggle), it
  takes it up at once; told while the room's objects are held still (`Room.HoldsStill`), it takes it up as its first
  turn after begins, however long they are held, the last thing told standing, as the cartridge's gate reads the
  trigger its switch's shot left only as its own handler runs (#406: a switch shot in G-Mode opens its gate on the
  update the room is let go). A toggle is lost on it while it is opening or closing, and until it has come to rest:
  the end of its move shown through one whole update, as the cartridge's gate wakes only at rest and clears a
  switch's telling as it comes to rest (#4194). One opened and remembered as plain comes back as a plain one,
  which no condition holds shut any more: its
  data may give it other timelines and other kinds of hit that open it for then, as a red door's cap comes back
  blue.

| Barrier setting | Meaning | In this game |
| --- | --- | --- |
| Health | How much damage opens it. | A blue door, 1. A red door, 5. |
| What damages it | The amount each accepted `HitKind` takes off. A kind not listed does nothing. | Blue: any, 1. Red: missile 1, super missile 5. Green: super missile only. Yellow: power bomb only. |
| Held shut by | An optional `Condition`. While it is false, nothing damages the barrier and it shows as sealed. | Grey doors: enemies cleared, a boss defeated, a story event. Eye doors: the eye, an ordinary enemy, is dead. |
| Opened by | Its health running out; or being told to open by a trigger, a switch or a sequence; or the player coming within a set distance of it, in which case it closes again when they have gone. One that opens so does not look for the player on every update: it looks each time the look it rests in, shut, held shut or open, has played through (none of them loops), and the look that follows is played from that very update; whether it is held shut is looked at then too. As its room is set up it stands open and unseen; at its first look it stays so, or is shut at once with no closing shown, or, held shut, shows itself shutting. Where it takes its turns with the enemies, its solid part stands out the update on which its opening ends: the cartridge counts what Samus can run into once a frame, before any enemy's turn, so she is stopped by it once more. | Shutters and gates are told to. The Ceres doors open when Samus is near: they look every second update, slide open over twenty from the update they see her, and stop her on the twenty-first. |
| When open | Gone; or slid aside and able to close again. | A door cap is gone; a gate slides. |
| Comes back | Never; when the player has passed; when its room is next set up. | A door cap returns when the room is next set up. |
| Remembered as | A name; once opened and remembered, it is set up open, or as a plain barrier. One set up open stands open with no opening shown (`StandOpen`), as one does in play begun in a room where it was opened before. | A red door, once opened, is a blue door from then on. |
| Tells when opened | Things told a word as it opens. | A gate's switch tells its gate to open. |
| Looks and sounds | From its data: how it shows shut, held shut, hurt, opening, open and closing, and the sounds of opening, closing, a hit that wears it down and a hit while it is held shut. One that shows itself opening goes on blocking until it has, and one held shut as its room is entered may show itself shutting first. A look
that plays once gives way on the update after its last, so a barrier hit on one update whose opening lasts eighteen
stops blocking as the eighteenth update after that one is played, and what moves next passes. A look's
steps may say whether the barrier stands in the way meanwhile, by the cues "passable" and "blocking" (an item's
shell is air, then solid, then air as it bursts), and how far down from its top its solid part reaches, by
"solid_height:" and the pixels (a gate is solid a block further at each image of its closing, and its housing
stays solid while it is open); what the first step of its open or shut look says holds from the moment the look is
taken up. One whose data says so (`opens_around_player`) opens, resting shut, as the player's middle comes to lie
inside its solid part: a gate never keeps the player in its column. An `Item` under a barrier that has not finished opening
(`Barrier.HasOpened`) can be neither seen nor touched, however passable the barrier is. A `BlockType` that
`blocks_while_crumbling` goes on blocking, broken, while the pictures of its breaking or regrowing show: the block
an item is hidden in does, so the item can be reached only between them. | A door cap flashes when a missile wears it down and swings open. |

Door caps, gates, shutters, breakable walls and the shell around a held item are all `Barrier`s.

**Things built from these, not types of their own.** Apply move 1 before adding a kind.

- **An elevator** of this game is not built from these: it is the game's own `Elevator` (`game/objects/elevator/`),
  because the cartridge's ride is its own thing, update for update. Samus arms it by standing on the blocks it
  rests on, as she moved upright and settled, or as she stood up from a crouch there (the cartridge's change of pose
  tests the ground under her as the standing pose, an update before her first move upright, and makes the test even
  for a stand-up then refused for want of room); the elevator hears of
  that on its next turn, and a fresh press of its way on that turn starts the ride (without one the door is disarmed
  again). The ride's start takes every shot and bomb of hers away, her charge and the wait her shots and bombs share,
  ends a charged or hyper shot's glow of her suit where it stands and starts a full charge's pulse over
  (`Samus.EndShotGlow`), and ends her run's speed but not her boost, which outlasts the ride as the cartridge's count
  of it does. She then
  rides in a state of her own (`RidingElevatorState`): facing forward, held a set height above the elevator each time it takes its turn, and
  moved by her own step down of one pixel, which only the terrain under her feet stops. While the ride is leaving
  that step is what meets the door of the shaft, so the door is entered when her feet reach it and not when her
  body first overlaps it; she meets no exit by overlapping it while she rides. The ride itself is the session's
  (`ElevatorJourney`), since it outlasts the room: the door's passage turns a ride that was leaving into one
  arriving, the elevator of the room reached starts from the height rides arrive at with her on it, and after the
  passage comes back to where it rests, asks for its sound to stop and lets her go, still in the front view
  (`StandingForwardState`): there she moves nothing, fires nothing and does not stand at the elevator's door, until
  right or left is held and turns her that way. Resuming from the pause
  disarms the door and leaves the ride as it stands, so a ride down that reaches its door disarmed begins the
  passage without its wait.
- **Maridia's tube** is a room sequence of its room (`TubeRide`, `game/rooms/maridia/`), one for each end, started
  by coming in at that end. While it plays it holds the player's own update still, so Samus stays exactly as she
  came in; at the end of each update it puts her on the tube's middle line, moves her by the ride's speed through
  the terrain, has the room test its exits again, and lets the speed gain unless that would pass the fastest. The
  doors at both ends are passed as any other.
- **An item held in a shell** (a statue's orb) is an `Item` with a `Barrier` around it. The item cannot be touched
  until the barrier is open, because the barrier is solid.
- **An item hidden in the wall** is an `Item` behind a block. It cannot be seen or touched until the block is gone.
- **A door's cap closes behind the player.** A `Barrier` may name the entry point of its room that lies through
  it (`ClosesBehindEntry`): entered there, it stands open as the room is set up and plays its "closing_behind"
  look, letting through until the step that shuts it. This game's caps all do, as the cartridge's door closes
  behind Samus: its doorway is air for the first updates of play in the room.
- **A boss room's locked doors** are `Barrier`s held shut by "this boss is not defeated". One that does not shut behind the player until something has happened is held open by a condition as well (`HeldOpenBy`): it stands open from the room's setting up, nothing remembered and no one told, showing its `held_open` look over and over; the condition is looked at each time that look has played through, and once it no longer holds the barrier plays its `let_go` look, standing open still until the step of it that shuts it (`shut`). So the Bomb Torizo's door does not shut until Samus has the Bombs, and then stands open forty updates more, in which she may leave by it. The `BossEncounter` does
  not touch them.
- **A switch** is a `Barrier` with one health and no body to speak of, whose opening tells another barrier to open.
  A gate's switch never opens itself: each hit that would open it tells its gate to "toggle", which opens a shut
  gate and shuts an open one, and is ignored while the gate is still moving.

### RoomSequence (base)

A scripted sequence belonging to one room. It lives beside its room's scene.

- **Owns:** its own timeline and progress through it.
- **Manages:** calling the methods of the room's objects, terrain, effects and camera at the right moments, and
  recording a story event when it finishes. One with something that must happen before anything else in an update
  is an `IOpeningStep` as well: the room calls that part as the update opens, while the sequence is running, and
  the rest where every sequence is stepped. One with a part the game plays as the room's animated blocks are played
  is an `IStepsWithBlocks`: that part is stepped with the terrain wherever the room steps it outside play, as
  through a door's passage, while the sequence is running, and in play the sequence plays it itself; this game's
  statue hall's guardians are, as the cartridge animates them among the room's blocks. One that holds part of the room still while it plays says so
  (`Stops`), as a ride that moves a player whose own update must not run; play adds that to what the player's
  state holds still. What must hold from the first moment, before any update is played, is done as it starts (`OnStarted`), as the room is set up for one that starts by itself; it knows its room from then on (`Room`). One that moves the player for the view to follow on the same update plays before the view does (`PlaysBeforeView`); every other plays after. On an update the room is held still a sequence does not move on; one with something that goes on all the same plays that part then (`WhileRoomHeld`), as this game's escape rooms keep their shaking's count and its draw of a random number going under the X-ray scope and a refill. One that moves the player has the room test its exits again (`Room.MeetExits`), since the
  room's own test came earlier in the update.
- **Does not:** hold behaviour that belongs to an object in the room, or exist outside its room.

### Other room parts

| Type | Owns and manages | Does not |
| --- | --- | --- |
| `RoomExit` | Above. | Have a body or a look, or know what stands in front of it. |
| `Liquid` | A room's body of liquid, of a `LiquidType`: its level, its rise and fall, and answering "is this point submerged". Its first move after its room is set up only begins its motion: no stage of a rise or fall, no turn of its tide, and no watcher told (`ILiquidWatcher`). A rise or fall goes by stages (an update that only begins its wait, the wait, the move), and the liquid says whether its last update was one of a rise or fall under way (`IsAstir`); what goes with a rising liquid, as this game's quake of lava and acid, keeps the room shaking by that (`Room.SustainShake`, which keeps a shake going for at least so long without starting it over). Its surface moves as an update opens, before anything acts; its pictures play on with the room's effects. Its level, its tide and how far the tide has turned can be read, for play begun in a room under way, which plays the liquid's own motion on to where it stood. Its type names the splash of something crossing its surface and the sounds of going under and of coming out, which the player leaves as their feet do. It may wait a set time before it moves once told, and may have a tide that lifts and lowers its surface. Its level begins half a pixel down its line and keeps its part of a pixel when put at a height; a rise or fall that arrives leaves it on its line exactly. Something of the room may also set it heading for a height at a speed and after a wait of that thing's own (`Liquid.HeadFor`), as Norfair's Ridley raises the acid for his fight and drains it at his death; and still it for good (`Liquid.Still`), after which it neither moves nor turns its tide and no watcher is told, as Mother Brain's brain landing stills her acid and the number it stirred. It draws itself across the view as its type says, and says whether its pictures drift. | Apply physics or damage. The player and enemies ask it and act on the answer. |
| `RoomEffect` (base) | A room-wide condition: its look, and reporting that it is active and any ongoing damage it does. It is stepped as an update opens, before anyone acts, so that one started or told something during an update first shows it on the next, as the cartridge's haze, overlays and colour effects do; a kind that says so (`RoomEffect.StepsAsUpdateEnds`) is stepped as the update ends instead, after everything that may start it, as the earthquake is. The engine provides the base, the earthquake (side to side, up and down, or corner to corner) and `OverlayEffect` (pictures tiled over the view and drifting, as the data file of its look says: which pictures in turn, how far they move each update and with which of several winds (read from the number the room's chance last drew, at the digits its look names, with no number drawn: what is only for show never moves the chance on), how much they stay with the room as the view moves, whether they brighten, darken or cover what is under them, and whether they lie behind the room's terrain: fog, rain, spores, a haze; one with no look shows nothing: heat); a condition with rules of its own is the game's. `ColourEffect` is a change of colours over time: it plays the steps of its data file, each showing some colours of the room's pictures as others for a number of updates, on the room's terrain, its backdrops and the placed things it names; it shows its first step on its first update (one active as the room is set up shows that step's colours from then on, so that a door never brings the room in in its pictures' own colours, #4604), goes back to the step its data names or stays on its last, ends once a `Condition` it is given holds (its colours taken back), and begins again at its first step on every update another holds. Whatever starts one that the scene does not place adds it to the room (`Room.AddEffect`); it takes its turns here, before the player, and so first shows on the update after it is added, as a change the cartridge plays from its list of colour animations does. A change the cartridge's enemy writes to the colours itself is not an effect: its owner shows it at once (`Room.Recolour`). Each effect is held still with one group of the room (`RoomEffect.HeldBy`): a `ColourEffect`, and one that runs among them (`AmongColours`, as the heat, whose burn is one of the cartridge's colour effects), with the room's colours; any other with the rest of the room. Held still, it neither steps nor does its ongoing damage. | Reach into the player or enemies. |
| `Backdrop` | What is drawn behind and in front of the room: background layers, a scrolling sky, parallax. Its pictures are loaded as it is set up, and ahead of that as its room is made ready (`LoadPictures`, #4938). A layer may lie at a place in the room. A layer may be one that is not shown behind the room but taken from the colours of the room it lies behind (`DarkensRoom`: the room draws it over itself and all in it, under its liquid, at `RoomDepth.TakenFromRoom`, with the blend that subtracts, which a change of its colours keeps), as the cartridge shows the background of its waterfall rooms, whose effect lays the background behind the room (#4651). Once its room places it, it is drawn only within the room, each picture cut at the room's edges, so a display wider than the room shows nothing of it past them (`DrawWithinRoom`). A layer may step through pictures (`MovingFile`: a data file of the whole picture as it is shown by turns and how many updates each is shown), stepped with the room's tiles and counted as their moving pictures are, so the two keep time. `TurningFloor` is the backdrop that can be turned and brought nearer or farther about a point, with the visuals under it turning with it, cut at its room or not as the floor says (`CutAtRoom`): Ceres Ridley's floor is drawn, once a room places it, only within the room's area in the room's pixels however it is turned; the tilting Ceres shaft is drawn whole and the room's area takes in what it covers (`Covers`, `Room.DrawnArea`), so it fills the display (a screen that shows one by itself draws all of it); its picture may reach past the floor's own corner above or to the left (`PictureCorner`), so a picture made wider keeps every point of the floor where it was: this game's title is its cartridge picture spliced into the room it shows, for a display wider than the standard screen. Where its pictures have emission maps (the Wrecked Ship's screens that show metroids, and the little lights about them), a `BackdropGlow` draws the map of the picture shown now over it, unlit and added on, the world's dark undone for it, lighting nothing, while glows are shown. A backdrop that `Shines` is not darkened by the world's dark but shown at the light of the scene (`Light.Shining`): the escape's open sky, flashing red (#4256); the room generator sets it on a plain backdrop of scrolling sky. | Affect play. |
| `BackdropRedGlow` | A backdrop's picture drawn again over it through `RedAsShown`, made by a backdrop that glows red as shown (`Backdrop.GlowsRedAsShown`, which the room generator sets on the backdrop of a room with one of the escape's red flashes) and drawn as the backdrop draws its picture (`Backdrop.DrawPicture`, the banded sky's bands included); the backdrop hands it the colours each effect shows it. What lies behind the escape's rooms shines red in a flash through the world's dark (#4283). | Affect play. |
| `BandedBackdrop` | A `Backdrop` whose picture slides sideways in bands of rows, each at its own speed, as the layers of a sky do: the picture lies in the room as its scroll share says and each band is shown moved along by how far it has drifted, in whole pixels. | Its bands' drifts, from its data file. A backdrop that only drifts as one piece is a plain `Backdrop`. This game's scrolling sky is one: its rows are the room's, so it moves down the screen with the room, and it does not follow the view across. |
| `TerrainGlow` | What of a room's tiles glows by their pictures' emission maps (#4393): each map drawn over its tile, unlit and added on, the world's dark undone for it, lighting nothing, as a backdrop's glow is. Its terrain makes it as it enters play lit, at the depth of the tiles' parts in front and after their light there, so it lies over every part of a tile, a housing's front too, and draws its pieces again as its tiles change; it is shown while the glows are. The extractor writes a tile's map beside its picture (`<picture>.emission.png`): the lamp on the housing each growing shutter hangs from, of the lamp's lit colours alone within the lamp, its amber heart (`EngineAssetWriter.WriteShutterLampGlows`); an elevator platform's zaps and blinking lamps, of what of each of its tiles' pictures changes from picture to picture (`EngineAssetWriter.WriteElevatorPlatformGlows`), whose light is `TileLamps`'; the glass of Mother Brain's tank, whole or breaking, of its blues and the white glints touching them, not the wires and stand within it (`EngineAssetWriter.WriteMotherBrainGlassGlows`, #4615), whose light is `TileLamps`' too. | Light anything, or affect play. |
| `TileLamps` | The light a room's lamps set in its tiles throw about them (#4570): each tile whose kind lights (`"lights": true` in its layout, `TileDefinition.Lights`: the extractor sets it on an elevator platform's tiles and on the tiles of Mother Brain's tank that show its glass, `EngineLayouts.MarkLighting`) casts a glow's light (`GlowLight`) shaped as what its picture's emission map shows now, in that map's colour, following the tile from picture to picture and dark while its picture shows nothing glowing; set in rock, it casts from the open nearest it (`Terrain.OpenNear`), as a glowing thing set in rock does. Its terrain makes it as it enters play lit, where any of its tiles lights, and it finds the tiles again as patches change them. Shown while the glows are. Other tiles' glows light nothing. | Affect play. |
| `VisualFront` | The part of an `ActorVisual`'s picture that lies in front of the things standing in a room, drawn at the depth of the tiles' own such part: a picture made from the room's blocks (a station's display, a door's cap, a gate) has that part beside it as a tile's has, and the visual makes this the first time its picture has one. Without it such a picture lay under the front part of the tiles it stands on. In front of the room's things, nearer than every light in the room, it takes none itself and is lit about its outline only (`EdgeLight`), unless its thing gives off its own light, or its visual is lit as one body (`ActorVisual.LitAsOneBody`): then it takes the lights its visual takes, all over, as a power-up's orb, drawn in front whole, takes its own core's light on its shell (#4400). | Be made or placed by anything but its visual. |
| `Enemy.InFrontOfTiles` | That an enemy's pictures lie in front of every tile of the room, as its data says ("in_front_of_tiles", written where the cartridge draws every one of its frames so): it is drawn at `RoomDepth.InFrontOfRoom`, over the player too, whatever its standing. The cartridge can show a sprite over the front tiles and still under the player; a room here draws in one order, so the tiles win, and an enemy for which standing behind the player matters more says so in its class (Ridley in Norfair). | Be said for one picture of an enemy and not another. |
| `Standing` | Where something stands among what stands in a room, against the player: rearmost, far behind, behind (where a thing stands unless it says otherwise), just behind, in front, frontmost; and, for what is launched, hindmost and foremost, behind and in front of all of those, and topmost, in front of everything launched too and of every tile of the room, those drawn in front of its things as well (`RoomDepth.Blasts`): the cartridge draws the bursts of Samus's shots and bombs over every tile, so a burst at a wall is not hidden by it (#4804). Foremost is where what is launched and left lies when nothing says otherwise: the cartridge draws the dust, the blasts, the drops and most of what its enemies launch over Samus and over every enemy, and the few it draws behind say so (the eye door's smoke, Mother Brain's death blasts, the Ceres debris). A projectile's settings name its own ("standing") and that of the effect it leaves on ending ("ending_effect_standing"), which need not be the same: this game's shots of Samus's lie just behind her and burst topmost, as her bombs lie: the cartridge draws her bombs and the blasts of her bombs and shots before all else, over what its enemies launch in front as well. This game's extractor gives each thing an enemy launches one of the last two from the cartridge's own depth for its kind, which draws nearly all of them behind Samus and behind the enemies. Each is one of the room's depths (`RoomDepth.Of`), and the player has a depth of their own between them, so which is drawn over the other does not depend on when each came into the room. An enemy's data names its own ("standing") and its class sets it where it changes in play (`Enemy.Standing`); one picture of a thing stands apart from the rest by `RoomDepth.Stand`. | Order things of one standing, which stand in the order they are in the room; say where a picture lies against the room's tiles. |
| `RoomTurn` | A turn the room is shown with (`Room.ShownTurn`): the player, what the player launches, and the objects of the room the turn names, are drawn where turning them about a point puts them; what it does not name is shown where it stands. Ceres's tilting shaft names its steam and not its doors, and shows them at its picture's own tilt. | Change where anything is. |
| `ISetInRock` | A thing set in the room's rock, a door's cap (`Barrier`) or a face block (`FaceBlock`): a shake that throws the room's tiles (`Earthquake.ThrowsTiles`) shows it thrown with them, as part of the wall it stands in, so a Super Missile's blast shakes the doors and skull blocks with the rock about them (#4402), an enemy set in rock taking no shake of its own (`Enemy.ShakeFor`) from a shake that throws the rock, which cancelled the rock's across; what else stands in the room is never thrown. Where it is in play does not move. | Change where anything is. |
| `Camera` | The view onto the room. A room is a grid of screens, 256 pixels each way, each closed to the view, open, or open with the view aligned to its top (`ScreenScroll`). Each update, once everything has moved, the view follows the player by how far they moved and a pixel more, toward keeping them at the place in the view the room gives (`Room.PlayerInView` by the way the view leads, `ViewAboveWhileRising`, `ViewAboveOtherwise`; rising is the player's own word for it, `Player.IsRising`, which a rise slowed to rest or past it still is until their state turns it into a fall); it is stopped by the room's edges and by closed screens, and on an update the player did not move a whole pixel it drifts clear of a closed screen by itself. Its place has a fraction of a pixel. It can be placed (`Place`), moved by a script (`MoveTo`), told where the player is to be taken to have stood (`CapFollowAcross` and `CapFollowUpOrDown` (which hold the view to following a player by so many pixels and one more, as the grapple's line holds it to twelve where it places Samus, and her shinespark's flight to fifteen across and fourteen upward), `TakePlayerToHaveStoodAtX`, `...Y`, `ShiftWherePlayerStoodDown`, and asked where that is (`PlayerTakenToHaveStoodAt`, from which this game works out the cap of its own for a Yapping Maw's and Draygon's hold): a door's passage tells it where its scroll left her, and the player tells it whenever a change of form moves the middle of their body, so crouching, curling up, standing up and landing are not followed as moves. A form fitted as a state is entered comes once that update's movement is made, and says outright where they stood, which hides the update's way down; a change that keeps the feet where they were shifts where they stood by its own lift), made to follow slowly (`TrackSlowly`), and kept at or below a height (`ViewFloor`). A room may hold the view at one place instead (`Room.ViewHeld`, `ViewHeldAt`). One per session. | Affect play. |
| `IScrollCells` | How each screen of the room being played lets the view in: what the camera reads and what zones write. The game supplies the keeper (`GameDefinition.CreateScrollCells`), which is given the room's own screens from the room's version (`RoomVersion.Screens`); the engine has none of its own. | Know why a screen changes. |
| `ShownView` | The part of the room on the display, which may be wider or taller than the standard screen the camera sees (`GameSession.StandardScreen`, the project's viewport size): the camera's view and as much more of the room about it as the display has room for. The view play scrolls by is the camera's. Which enemies take their turns and how far shots go before they are gone are decided by all this shows, and not by the camera's view alone, where play is not held to the cartridge's (`GameSession.PlayView`, `GameDefinition.PlaysByDisplay`); nothing else in play reads it. Each way it shows the camera's view in the display's middle, but where that would show past the room's edges or past screens closed to the view it moves over, aligned to that edge, as far as the camera's view stays whole on the display; only open screens count, those the camera's view is in among them, so a view drifting clear of a closed screen opens nothing; a screen closed to the display alone (`CloseToDisplay`, `OpenToDisplay`, from a room's `ScreenClosedToDisplay`; a room entered has none) counts as closed to it, while the camera goes by the room's own screens; where the open stretch is narrower than the display it stands about the stretch's middle, as far as the camera's view stays whole on it, but where a closed screen with priority (`Room.PriorityScreens`, which the room generator sets for the rooms it lists: Parlor's hidden area at its top left, and the screens behind Crocomire's wall, where it waits as the wall rumbles with one screen of the arena left open, #4216) lies beside the stretch on one side and not the other, in the rows or columns the display shows, it stands against that side, so the closed screen it shows is the other side's. Down it shows each open screen to its bottom, below where the camera's view rests; a room that hides something there (`Room.HidesBelowViewRest`, which the room generator sets for the rooms it lists: the room after Spore Spawn, Kraid's room, whose floor hides his body until he rises, the Plasma Spark Room, whose green door's tube goes on below as the Toilet's purple glass, #4091, and Phantoon's room, whose floor's rows below its last the cartridge shows are drawn in front of him, #4709) shows nothing lower than the camera's own view can reach, counting down only the column the camera checks as it goes down, and what the taller display has over never goes below that: past the room's bottom where the stretch reaches it and not the top, and otherwise above the stretch. A room that holds its view at one place (`Room.ViewHeld`) is a framed shot, the opening's flashbacks: the camera's view is always shown in the display's middle, and the opening's frame for its flashbacks (`ScreenFrame`) covers what lies beside it. It holds this as a shift from where the camera alone puts the room (`Shift`, none when centred), the room's point at the standard screen's corner being the camera's corner and that (`CornerOf`). It follows the camera exactly, never lagging behind it; only when what it may show changes (a screen opened or closed, a row of other closed screens come into view, a door's passage letting it go) does it glide from where it stood to where it should now stand, so many pixels an update (`GlideStep`); a room entered or a new size is shown at once. Whoever moves the display itself holds it (`Hold`, `Release`): a door's passage holds it where it stood in the room left and carries it, step by step with its scroll, to where it will stand in the next (`ShiftFor` the view it comes to rest at). The host tells it the display's size (`Resize`). One per session. | Move the camera. |
| `ViewReach` | How far across and down the camera could ever show of a room from where the player can now get, so that a display wider than the standard screen does not show what lies behind a wall the player cannot yet pass (the cartridge hides much so, not by closed screens: the Morph Ball room's chamber behind its power-bomb wall). Where the player can get is the room's tiles a body could pass through (`Terrain.IsPassable`: open space, slopes, blocks not solid or giving way when stood on), reached from the player's tile, found afresh each time the room shows itself, so a wall broken widens it at once; from each, the camera keeps the player at the room's place in its view, which says how far either way it could show. `ShownView` keeps to it both ways. Should the camera, following the player, ever show more of the room than the reach allows, the reach was wrong for the room: it says so in full on the console, once, and allows everything until the room is left. A camera moved by a door's passage or held by the room is not checked. The room has one. | Affect play, or decide what is a secret beyond what the terrain says. |
| `HiddenArea` (`engine/world/objects/hidden_area/`) | Parts of a room kept hidden on a display larger than the camera's view until the player has been in one of the places that reveal it, and shown for good from then on: for a secret the cartridge hides only by the edges of its screen, which a larger display would show. It is given the rectangles within which things are hidden (`Hides`) and the places that reveal it (`Reveals`), both in the room's pixels, and may be given a condition that reveals it as the room is entered (`RevealedWhen`: the Climb's escape route from Mother Brain's defeat on, #4617): the column of the blocks that close it off, and every way in that is no secret, such as a door of its own. It covers what it hides with black over everything of the room, under the room's liquid, overlays and fog as what lies past the room's edges is, so it looks as that does with no edge between them (`RoomDepth.NotThere`; over the liquid, Halfie Climb's cover stood out pure black against the water-tinted dark about it, #4602), or, where black would stand out against what is about it, with a picture of the room's own (`Cover`, in the room's set of graphics, and the part of it laid, `CoverPart`), laid again and again from the room's corner so its pattern keeps to the room's, no light falling on it (#4532), or with the room's own tiles in a rectangle beside it (`CoverFrom`), laid so too, where the rock about it is of mixed tiles that one picture would not match (the Pit's shaft and chamber, #4554), lying as those tiles do, under the liquid and the fog laid over the room, and over the fog as the rock would be (`RoomDepth.HiddenUnderRock`: under it, the Wrecked Ship's low haze lay on the hidden tunnel's floor and showed its shape, #4534), whatever the camera shows: what it hides is to lie where the cartridge's camera never goes before a reveal is reached, and a rectangle placed wrong shows as one. Revealed in play it fades away over a quarter of a second; found revealed as the room is entered, by progress or by where the player arrives, it is not there at all. Its revealing is a fact in progress, by its remembered name, so it stays shown however the room is left. The room generator places them from its list (`HIDDEN_AREAS`): the Warehouse Entrance's middle column, and the Climb's two loops on the right and its way out at the bottom left, and the pocket left of Mickey Mouse's shaft, behind the morph ball's tunnel in its wall, and Red Fish's morph ball tube to its shaft (#4539), and Halfie Climb's corridor along its foot past the morph ball's pipe (#4602); with a cover from its list of covers (`HIDDEN_AREA_COVERS`), the Lower Norfair Fireflea room's statue's mouth in its backdrop's not-quite-black (#4533), and the Wrecked Ship main shaft's secret tunnel in the ship's plain wall (#4534). | Affect play. |
| `CameraZone` | One screen of a room, by where it stands, as something that can be told how to let the view in: "close", "open" (the way the zone opens, `OpensTo`), "open_fully", "open_to_top". It may be told something as the room is set up (`ToldAtSetup`). It may stand below the room's last row, for a game that keeps such a screen's state. | Hold the screen's state, which is the room's. |
| `ScreenClosedToDisplay` | One screen of a room, by where it stands, closed to the display alone as the room is set up (`ShownView.CloseToDisplay`) until it is told to "open": for what the cartridge never shows before the player reaches it, which a display wider than the camera's view would. The camera, and play with it, go by the room's own screens as the cartridge's do; the display shows the camera's own view in the screen and nothing of it beyond. The room generator places them from its list (`SCREENS_CLOSED_TO_DISPLAY`), each with the trigger that opens it, if any: the Morph Ball room's power-bomb wall, its screen kept off the display until Samus is in the wall's first tile from the right (#4195), what of play is there staying the room's (#4530). | Close or open a screen to the camera, or affect play. |
| `ScreenShownToDisplay` | One screen of a room, by where it stands, closed to the camera that the display shows (`ShownView.ShowToDisplay`) for as long as the room is played: for a room whose camera keeps to one screen at the room's edge, where a display wider than the camera's view would stand about that screen and show nothing past the edge; it shows the screen beside it, the room's edge kept at its own, whatever the room's screens and the display's reach say (#4597). The camera, and play with it, go by the room's own screens. The room generator places them from its list (`SCREENS_SHOWN_TO_DISPLAY`): the Watering Hole's and the Spring Ball room's screens beside their left columns (#4412). | Close or open a screen to the camera, or affect play. |
| `ViewFloor` | A height the view's top is kept at or below while it holds; told to "release" or "hold". | Anything else. |
| `Trigger` | A region that calls one named method the first time the player enters it, optionally only when a `Condition` holds; or, where it says so (`WhileTouched`), on every update the player touches it, by a move of their body tried into it or by their own place lying in it, or, in a state that has a reach of its own, by that reach alone: a change of the view's limits is told so, and so goes on holding against another's while the player stays in it. It is the player's body that enters it, or, where it says so (`MeetsMiddle`), their own place: the escape's wall and rising acid are set off by where Samus is. | Hold logic. |
| `Barrier`'s reactions | A barrier's data may list reactions as an enemy's does, for the hits that pass it or that it swallows; they are asked before it is worn, opened or refuses. This game's Ceres doors have them, written from the old enemy they were: shut, a shot that is not plasma is spent on one unseen and a plasma beam flies on. |
| `Barrier`'s solid by its look | A barrier's timeline may say, step by step, how it stands in the way: "passable" or "blocking"; "solid_height:" and so many pixels from its top; "solid_ends:" and so many pixels at each end of its length, the middle letting through (its far end is a second solid collider of its scene), and "solid_whole" again. This game's door caps are solid at their two end blocks only while nearly open, where the cartridge's are. |
| `Relay` | Turning a word it is told into what the room does about it, by its rules: putting a terrain patch in place. A door come in by tells a relay to start the treadmill it starts; the escape tells one to open the animals' passage. | Hold behaviour, or accept a word it has no rule for. |

**Why, and extending it.** A room is a container that forgets. That one decision is why "remembered as" and
"present when" exist: instead of each object managing its own persistence and each room having variants, there is
one rule for surviving and one rule for being there. The room object kinds are deliberately few and general,
because most fixtures of the old game turned out to be a `Barrier`, a `Station` or a combination. Before adding a
kind, try to build the thing from existing kinds placed together; the list under "Things built from these" is the
pattern. A fixture needs its own kind only when it has behaviour none of them has. When a barrier, platform or
station needs to do one more thing, that is one more setting or one more choice within a setting. When a block
needs a new rule, it is a new choice in the block rules table, and the question is whether it is still "a tile
with a rule" or has become an object; if it needs its own state machine, it is an object.

## 6. Actors (bases in `engine/actors/`; this game's actors in `game/`)

### Player (base)

The engine's player controller: what a metroidvania's player character is. A real class with real behaviour. Lives
in `engine/actors/player/`. It is abstract: some things are a game's to say and have no answer here, since this
game gives its own for every one (`Player`'s abstract members). Among them are how gravity adds to a fall and where it stops (`AfterGravity`), the aim
the input asks for (`AimFromInput`), what a hurt does beyond its damage (`OnHurt`), the state a wall leaves a
runner in and when the player has moved as one run into a wall (`StoppedByWall`, `MovedAgainstWall`), the side the
player's pose is on, which a hit that says neither where it is nor which way it goes comes from (`PoseFacing`: this
game's moonwalk looks one way and goes the other), how ongoing
damage becomes whole points (`OngoingPointsTaken`), what the room's liquid adds to an update's ongoing damage, by
what the update gathered before it (`LiquidDamageAdded`: this game's hard mode doubles it as VARIA does), what a shot inherits of the player's movement
(`ShotVelocity`), the energy a hit takes (`DamageFrom`: this game's hard mode doubles it before her suit), the state the player is in next as one gives way to
another (`Entering`), and whether a knockback asked for renews one the player still carries with no throw
(`RenewsKnockbackCarried`: this game's Samus out of a damage boost, whom Mother Brain's push then knocks back no more), and what turning to face out of the screen does to the player's body and place, as a station they stand in turns them (`TurnToFaceOut`: this game's front pose, lifting her as the cartridge's turn does; let go in that body she is at rest standing facing the screen, `StateAtRest`). The engine's checks play a stand-in player that gives the plainest answer to each
(`StandInPlayer`, with the checks).

- **Owns:** position and velocity, facing and aim, the state machine that says what the player is doing, the
  `Inventory`, the `Weapons`, health, hurt and invincibility, ongoing damage, colliders, and the `ActorVisual`.
- **Manages:** turning input into movement and actions, moving with the shared `Mover`, firing, taking a `Hit`,
  collecting pickups and items, and applying to itself what the room reports.
- **Provides the standard states**, each working and tunable: standing, running, crouching, crawling, changing
  posture, turning, jumping, falling, turning in the air, wall jumping, knocked back, held, using
  a station, dying.
- **Standard mechanics are properties of the controller**, switched and tuned by the game, not code the game
  writes: whether the player can wall jump, crouch, crawl, or jump while crawling, and each one's numbers. Crawling
  is the low form: a smaller body that fits low gaps, with its own movement on the ground and in the air, and the
  change into and out of it. A game that shows its low form as something else supplies the look, not the mechanic.
  An enemy says its own size where it stands (`Enemy.OwnRect`) and whether no hit can land on it for the moment
  (`Enemy.IsSafeFromHits`), for what measures itself against the enemy and not against what its pose gives of it to be
  hit: Samus's grapple line reaches an enemy by its own size and eight pixels more each way, as the cartridge's does.
  The crawling state says whether the low form is off the ground by what it is doing (`CrawlingState.IsAirborne`: fallen
  off a floor, jumped or bouncing), for a game whose enemies choose by what the player is doing and not by what lies
  under them, as Mother Brain chooses her attacks by Samus's movement (`Samus.MovesAsAirborne`).
- **A mechanic may need equipment.** Each of those mechanics has a second setting naming the equipment that must be
  switched on for it to work, empty when it needs none. The states ask "may the player do this now", which is the
  switch and the equipment together. A game ties an item to a mechanic by naming it there, with no code.

| System | What the engine does | What the game supplies |
| --- | --- | --- |
| States | The state machine, the standard states, and the rule that a state holds its own data. | Extra states of its own. |
| `Inventory` | Equipment owned and switched on, and equipment lent (switched on and not owned: `Inventory.Lend`, which a save does not keep), energy and reserves, ammunition and capacities, and a count run below nought as the cartridge's signed words run (`Inventory.TakeOneRunningBelowZero`), which still has some to spend and is saved and loaded as it is; what of it was carried over a reset of the world (`CarryOver`) rather than given by the world since (`Collect`, `Expand`, `Collected`, `CollectedCapacity`): an item found again takes back its share of what was carried, and adds nothing beyond it; saving and loading, the carried books with it. | Which equipment and ammunition kinds exist. |
| `Weapons` | The selected weapon, charge, cooldown, cost, the limit on live projectiles (counted, `Weapons.PlacesCounted`: the places held, unless a volley put out at once has put the count at its own number whatever else was out, `CountPlacesAs`, or a place was taken over one held, which counts one more; never below none, and the places held again on entering a room: this game's special attack puts the count at its four lights, and what may be fired and what a shinespark's crash lets loose go by the count, as the cartridge's count of her shots does), combining switched-on properties into one `Hit`, and spawning the `Projectile`. A weapon may list pools the wait between shots holds it back only with something out of (`unwaited_with_none_out`): this game's first bomb is laid whatever wait a beam's shot left. A weapon that fires on a press and says so in its data (`press_carries_over`) takes a press seen on the update before as well (`Player.InputBefore`, which the room gives on each of its updates and a door on each of its waits and fades), so one made an update before the weapon could fire, or on the last update of a door, still fires it; a weapon that fires while held besides (`held_cooldown`) fires only while held, and a press of this update or the one before leaves the plain wait after its shot where the hold alone leaves the longer. A projectile of the player's that is no weapon's shot may become one where it is (`Weapons.Become`: the weapon's shot for equipment that is named, not what the player has on, in the places the projectile held), as this game's shinespark echo and a special attack's light become an ordinary beam shot when a gold ninja turns them away. A weapon whose shots inherit the player's movement asks the player for the speed a shot leaves at (`Player.ShotVelocity`), which is the game's rule to give: Samus gives the cartridge's, kept in `game/compatibility/` (`ShotInheritance`: the whole pixels of her last move the shot's way, the part of a pixel of the record before it, a quarter for a shot upward), fed by each move of her body (`Player.OnBodyMoved`). The limit is a pool of places (a projectile a game launches for the player by itself can be had to hold one, `Weapons.TakePlace`, and a pool's size asked, `PlacesIn`: a shinespark's echoes, let go, each take one of her shots' places): weapons that name the same pool share its places (this game's beams, missiles and super missiles share five), and a weapon may besides give a limit of its own firings out (`most_out`: this game's power bomb takes one of its bombs' five places, and only one of it may be out), and may say that a firing the player cannot pay for still takes its places, held by nothing, and lengthens the wait by an update (`holds_place_unpaid`: this game's power bomb asked for with none left, whose place the cartridge counts before it finds none to lay), which are not a firing of it out and come free only as the player's shots are reset on entering a room (`Weapons.ResetWithRoom`), one firing takes the places its weapon says (a beam one however many projectiles show it, a super missile two) or one for each projectile, and a place is given up only once the projectile has ended and what it left on ending, its effect or its burst, is gone too. The wait before the next shot can be made at least so long by whatever has hold of the player (`WaitAtLeast`), or set outright, shorter or longer, by something that takes the weapons over for a while (`SetWait`: this game's special attacks, whose lights each set it while they live). A weapon that charges fires a plain shot on the first update its attack is held and counts the hold from there; let go, it fires charged, or plain where its data says a part charge fires. One that does not charge fires on a press, and while held where its data gives a wait for that. A variant may have its own sounds and waits, and may say the weapon does not charge while it applies. A state may refuse the shot while the weapons still run (`PlayerState.LaunchesShots`): the charge counts and the wait counts down, and only the shot is refused, at no cost, as this game's hold by Draygon refuses it while Samus struggles, so that an attack pressed then and let go fires the plain shot the press could not. | Each weapon and each property. A charge being built is the player's and not the selection's: it stands through a change of weapon and while a weapon that does not charge, or one that cannot be used, is selected, and ends only when it is let go or dropped (`DropCharge`). |
| Abilities | Equipment changing what a state does, and an ability with its own lifetime running as a child of the player. | Each ability. |
| Body powers | Below. | Each power. |
| Ongoing damage | Below. | Which equipment cancels which source. |
| Being moved | Anything that moves the player against their will asks for the matching state and passes its data. Nothing sets flags or velocities on the player. | Extra such states. |

- **The order of an update.** A state does not change the moment a button is pressed. Each update: the state the
  player is in is asked what the input wants of it (`Asked`: another state, itself to carry on, or nothing); the
  player then moves as the state they are still in (`Move`) and settles where that leaves them (what they stand on,
  what the blocks they are in do to them, the room's ongoing damage); and only then does a change take effect, by
  this rank: the state's own end (`Ended`, a turn done); something that interrupts the player (`Player.Interrupt`:
  a knockback, and whatever else a game throws them with), which stays waiting when the state's end comes first;
  what the movement itself met (a landing, a floor walked off, or a ceiling met in the air, which leaves them in the state they are in; a landing an interruption outranks is not taken, and the player's speed across is not brought to rest by it: `Player.LeaveLandingUntaken`; a state entered in its place may take back what the landing did of the state it interrupts, as this game's bomb jump has the low form take its landing back (`CrawlingState.TakeBackLanding`), the cartridge's ball keeping the air's pose under a bomb jump, where under a knockback its landing stands); what the input asked for; and last, when the input
  asked for nothing, what the state does unasked (`Unasked`). The state entered sets itself up as the update ends
  and first moves on the next, so a jump asked for while running still runs that update and rises on the next. A
  game's player asks for states of its own through `ChooseState`, ahead of the state's own asking. `ChangeState`
  is for whatever takes the player over at once (a hold, a script, a station) and drops an interruption that was
  waiting. Whoever asked for an interruption may withdraw it while it waits (`Player.WithdrawInterruption`), as this
  game's bomb jump that ends by itself, at its top or a ceiling, loses the throw a bomb asked for on that update
  (`Samus.WithdrawBombThrow`), as the cartridge's end of a throw clears the bomb's request before her pose changes
  are taken. The places of a pool of the player's shots are numbered from nought and what is fired takes the lowest free, so a game can ask where what holds a place stands (`Weapons.StandsIn`), as this game's Metroids are pushed from the first. A place is held until its shot has ended and what the shot left is gone, as a burst against a wall holds it; of the places a firing takes together, what is left holds only as many as its weapon says (`places_left_held`), the lowest, as a super missile's explosion holds the missile's own place and its unseen link's comes free as it ends; what a shot leaves when an enemy's answer ended it (`Projectile.EndedOnEnemy`) holds nothing, and the place is free as the shot goes. A hold may keep what the player was doing (`Player.HoldAsTheyAre`): the state is covered, neither left nor played (`StateMachine.Cover`, `Uncover`), and letting go has them go on in it with the speed they had, as this game's Yapping Maw lets Samus go. Left and right held together are no direction of their own: the player's intent reads them as the state they are in reads them (`PlayerState.ReadsBothAcross`: the way ahead running, crouched, turning and in a spin; the way behind standing, in a jump and falling upright; in the low form rightward on the ground and, in the air, the way ahead for one that cannot jump, neither through a jump of its own and the way behind as it falls for one that can; neither where a state does not say). A state names the form it is entered in (`PlayerState.EntersIn`), and the form is fitted before anything of the state is entered (`Player.FitForm`): fitted, the player is put where the fitting leaves them and the state is entered; not fitted, they stay in the state they were in and nothing of the new one happens; and where the fitting answers with another form (a game's own fitting may: a body with no room to stand is put in a crouch) they are in the state that goes with that form instead (`Player.StateFor`). The state machine asks its owner what it makes of each state before leaving the current one (`StateMachine`'s `admits`). A form changed in the midst of a state is asked for by `TrySetForm`, which says whether it was taken and takes no other form in its place; or by `TakeFormOrItsAnswer`, which takes the fitting's answer of another form and gives that form's state for the player to go on into, as entering a state does: the fall's and the jump's change of stance (this game's Samus, Down with the way ahead beside a wall, asks for a taller stance blocked above and below, and is put in the crouch, lifted, as the cartridge's fitting of a changed pose answers). The engine's own fitting takes the first place the form fits, with the feet where they are on the ground, and about the middle, then the feet, then the head in the air. A change of form moves the middle of the body at once, but the body and the hurtbox keep the shape they had until the player's next update begins, so whatever meets the player in between (the room's exits, the enemies' shots, pickups, objects) meets the body they had. The player keeps the state they last moved as (`MovedAs`), for whoever must know what they were doing
  through the latest movement whatever they have become since. A state says whether the player is in another's hands in it (`InAnothersHands`: held, at a station or dying, and not a knockback or any move of their own), which whatever runs only while the player plays reads. A state says what of the player the room's triggers are tried against (`TriggerReach`: their body, unless it says otherwise, or nothing). A state may say the player meets no exit by
  overlapping it (`MeetsExits`); whoever moves the player then takes them through one (`Room.EnterExit`). A held
  player meets none: carried over an exit they stay in the room with what holds them, which alone lets them go.
- **The update has two parts, with the enemies between them.** In the first (`BeginUpdate`) weapons fire, from the
  state, the place and the aim the last update left the player in, and then the input is asked. The room steps the
  player's own shots, then the enemies. In the second (`FinishUpdate`) the player moves, the change takes effect,
  and active body powers are delivered. So an enemy acts on where the player stood before this update's movement,
  a touch it lands interrupts the player on this same update, and a state an enemy puts the player into moves them
  on this update, having been asked nothing. A game says which body powers are at work as the second part begins
  (`BeforeMoving`) and as that update's movement goes, so they hold for whatever touches the player until then;
  one that belongs to the dash it says as a state steps the dash (`OnDashStepped`), so that movement which steps
  none, a change of posture or a knockback, leaves the body no attack; a dash that becomes momentum on that update
  has begun it first (`OnMomentumBegan`), so a power that momentum starts over is read as it then stands.
- **Speed across.** A state that steers keeps the player's own speed across as a size, carried the way they
  travel, with one of three conditions (`Steering`): *steered* (it gains by the state's move values, and the top
  speed replaces a speed that reads as past it); *unsteered* (nothing drives it: on the ground it slows to rest and
  is steered again, in the air it carries on as if steered); *reversing* (the player has turned and still moves the
  old way, against the way they now face, slowing to rest, then steered). A speed slowed exactly to rest keeps its
  condition one update more. `Player.Steer` and `SteerInAir` are the two rules; how a speed is read against its top
  and a dash against its cap is the game's to say (`ISpeedReadings`, from the `GameDefinition`; the engine has no
  reading of its own), and so is whether a speed up or down reaches so many whole pixels, which the ball's rebound
  asks of the speed it came down at (`Player.LandedAtLeast`) and a game may ask of the speed now
  (`MovesUpOrDownAtLeast`). A dash is a second speed on top, carried the same way, kept through the air while the player
  has momentum; `FoldDash` adds it into the player's own speed and leaves none. Meeting a wall brings all of it to
  rest. States that throw the player about (a knockback, a push, a script) set `Velocity` outright.
- **Standing** keeps no speed: each update a dash's speed alone still carries the player, and then everything across
  is at rest. A game may leave the player a dash's speed outright (`Player.BeGivenDash`), as this game does when
  Samus is taken out of a shinespark that has not crashed: she stands, or is let go, with the spark's speed across
  still to carry her one move. **Running** builds the dash while its action is held. A runner whose input asks for nothing still moves
  that update at full speed; then, if they had speed, they stay running, aiming as they aimed, the dash is folded into their speed, their
  momentum ends, and they slow, unsteered, each update, even if steered again, until past rest; they then gain one
  step and stand. Whether the update's movement left the player with momentum is kept apart from what their input
  then does to it (`Player.MovedWithMomentum`, beside `MovedAs`), for what a game times by the movement: this game's
  run times and counts its stride by it, as the cartridge animates Samus before it answers her input. A runner who lets the direction go but still aims stands at once. A runner stopped by a wall
  stands. **Turning** on the ground faces the new way from its first update and reverses by the turn's own move
  values for as long as the turn lasts, ending the player's momentum on each of its updates; it ends standing, or in
  whatever state it was given to lead to (`TurningState(then)`), and its end gives way to a jump asked for on its
  last update. Letting the new direction go during a turn makes the
  player steered for the rest of it. With no turn time set the player turns at once and runs on, reversing. A turn
  that leads to standing, begun standing in one of the player's jumpless aims (`PlayerValues.JumplessTurnAims`,
  `jumpless_turn_aims`), takes no jump (`TurningState.TakesJump`): a jump pressed during it starts none, and the
  game's own rules for a turn start nothing either; the way held still keeps it reversing. This game's is the turn
  aiming diagonally up, whose pose the cartridge gives no input list.
- As a change the input asked for (or the state's unasked carrying on) is about to take effect, the game's player
  is told (`Entering`) and may do something of its own or name another state. Of every change of state, however it
  comes about (asked for, met by the movement, or an interruption), the game's player is told as the state is
  admitted, before the one is left and the other entered (`Leaving`). A state the input asked to carry on
  is told so (`CarriedOn`), which is where a change within a state takes effect; it may answer with a state to go on into, as a change of stance whose form the fitting answers with another does.
- **Up and down.** A rise is a rise until something ends it (`Player.IsRising`): gravity slowing it to rest, or past
  rest, does not. The state the player is in turns it into a fall from rest on the update after it has passed rest
  (`TurnAtTop`), moving nothing down that update, so a rise that gravity brings exactly to rest takes one update
  more; letting go of the jump while rising cuts it to the game's cut speed, and where that is none it is a fall
  from rest at once. A move down is by the speed the player had; gravity then acts on that speed for the next update
  (`MoveDownUnderGravity`); a fall gains up to the fastest fall, and a rise past its top that no state turns gains
  without that limit. Landing (`Player.Land`) brings the player to rest across and makes them steered; a dash is
  left for standing to spend. A player may also be left adrift (`Player.Drift`, `IsAdrift`): in the air at rest,
  neither rising nor falling, by something that put them there without starting a fall. Gravity draws one adrift
  down as it wears a rise away, with no fastest fall and no top to be turned at; a jump is not cut short; a turn in
  the air and a change of posture press them down as they do on the ground, gravity left out; the low form is
  taken as on the ground, and falls from rest on its first move. They are adrift until they land or something
  gives them a rise, a fall or a speed up or down of its own. A player falling from rest is on the way down
  (`Player.IsFalling`) until they land, are pressed onto the ground, drift or rise, as the cartridge's vertical
  direction says: sand pulls them as one who moves, and its surface does not hold them as it holds one standing
  still.
- **In the air.** A jump keeps the jump's own move values from its start until the player lands: `JumpingState` is
  the whole jump, and `FallingState` is for walking off a floor and for being let go in the air. A jump from the
  ground may first gather itself for as long as `jump_start_pictures` last, moving nothing of the player's own. Both steer by the air
  rule (`SteerAndMoveInAir`): steered with neither direction held, the player stops across at once and does not move
  across that update; unsteered or reversing they carry on. A player taking up a new stance in the air (`AirStance`:
  their aim, and aiming level in a jump whether they steer the way they face or hold the attack, `AirArm`; a stance
  with the arm held out keeps itself until some other stance than the arm at rest is asked for) has their
  steering set afresh: unsteered while a dash still carries them, else steered. A jump holds a stance from its
  start: one from the ground starts in the stance of the aim the player has as it begins, their arm at rest, and
  holds it while it gathers, the input asked nothing but on the updates of a gathering before its last
  (`GatheringListens`; only where it lasts more than one, as in a liquid), when the jump held with the way behind
  turns the player and the jump with an aim or the way ahead, or the attack, ends it; a jump aimed straight down keeps that aim with the jump alone held; as the gathering ends the game's player is told
  (`JumpGathered`) and may name another state, which takes effect as a state's own end does; the stance the jump is
  then taking up (`StanceAsked`) is the one it gathered in, or the one that was held for where what is held ended it. Gathering, the player moves only as a dash carries them and by what they are given up or down; that move stopped going down lands them, as a fall does, and stopped going up keeps them as they are, outranking what the input asked, as the cartridge's jump transition pose does. A jump that carries on
  from something else starts in the stance it is given (`JumpingState(AirStance)`), or failing that the one the
  input asks for as it begins, and sets the player's steering afresh unless it is made to keep the steering the
  player has (`keepsSteering`): for a jump that only takes over the moving of a player already shown jumping,
  whose speed across was being carried, as this game's upright bomb jump that its own movement ends leaves her in
  the jump's pose it threw her in, steered or unsteered as the throw had her, as the cartridge's jump pose keeps its
  acceleration mode with no setup of its own. A change of stance within a jump takes effect only when the body can take the form
  of the new one, and the jump says so for that update (`TookUpStance`), which the game's player can read as it is
  told (`Entering`). An update with nothing at all held, or with the jump alone held by a jumper whose arm is held
  out, makes a jumper who still has speed unsteered
  (the dash is folded into their speed and their momentum ends) and takes a faller's dash and momentum. A jumper who
  had no speed as the update began, before it moved them, whose jump aims up or diagonally either way, lets that aim
  go for the stance of steering the way the player faces, so that the same aim asked again is a stance taken up anew;
  one who had speed then keeps the stance it has, even where the update's move brought that speed to rest, as the
  cartridge asks for the speed as it looks up the pose the input chooses. Steering
  against the way they face turns them in the air (`AirTurningState`): they face the new way at once and reverse by
  the turn's move values for as long as a turn lasts, ending their momentum each update; the turn cannot land, is
  not cut short, keeps its upward speed against a ceiling, and gives way to the jump or the fall it came from, a
  jump aiming level then being in the stance of steering the way they now face, and a turn made aiming diagonally
  down coming out aiming straight down. A turn in the air is made aiming as the player aimed before it: the jump
  and the fall test the turn before they read the aim from what is held. A fall with the arm held out level, or
  aiming straight down, reads up and down before the way behind (`PlayerState.PassesOverBehind`, which
  `Player.Intent` asks): with either held the player aims straight up or down and does not turn. A landing ends
  standing whatever is held.
- **Postures.** Crouching down, standing up, taking the low form and leaving it each last as long as the pictures the game
  gives them (`crouch_pictures`, `stand_pictures`, `crawl_enter_pictures`, `crawl_leave_pictures`; none is at once). For
  that long the player is in `ChangingPostureState`: they have the new form from the first update (a smaller form's body at once, a taller one's from their next update, as the cartridge sets a crouch's and a morph's size at once and a stand's a frame later; the drop into the low form is tried with the low body), the input is
  not asked, and they move across only as far as a dash carries them, their own speed kept. Through a change between
  crouching and standing they can attack, aiming as they did when it began (this game's Samus fires from heights of
  the change's own, `changing_to_crouch` and `changing_to_stand` in her shot heights); through one into or out of the
  low form they cannot. A stand asked of a crouch with no room to stand is refused and the player stays as they
  are: it was asked, so nothing else is that update, and their momentum is not ended. A
  change into or out of the low form made in the air goes on rising and falling; a fall of its that ground stops
  leaves the player at rest up and down, neither rising nor about to fall, so that the state the change leads to
  takes them as on the ground, as the low form does one adrift, where a slope leaves no ground to be found a
  pixel under them. A smaller form is taken as the body shrinks about its middle and the middle drops by as much
  as the body it shrinks from is taller, or as far as there is room, so feet the update's press left in sloped ground
  come up to its surface; the low form is taken so as from a crouch wherever the player is. How the room is felt for
  is the game's player's (`Player.DropIntoSmallerForm`), and this game's Samus feels for it in two goes, as for any
  change of her body of half a block or more. Leaving it leads to a crouch even in the air, which then walks off into a fall
  from rest. **Crouching** keeps no speed across: a dash still carries the player for the update and is then spent,
  while their momentum lasts until an update whose input asks nothing of the crouch. A press of the direction
  behind turns them round crouched (`TurningState`, crouched, which ends in a crouch and listens only for whether
  anything is held), aiming as they aimed before it; the direction ahead held stands them at once, with no change
  between. A crouched turn made aiming anywhere but level moves up and down as a turn in the air does
  (`AirTurningState.MoveDown`): gravity builds on the speed down, and the ground stops the move but keeps the speed,
  so this game's Samus falls by it as she next leaves the ground, as the cartridge's aimed crouched turn (its jumping
  turn's movement) leaves her. A fall entered by
  walking off a floor starts from rest unless the player is rising.
- **The low form** rolls on the ground while a direction is held, by the ground rule, turning by reversal; let go,
  it loses everything across after that update's move and sits still. Rolled off a floor it falls from rest. In the
  air, steered with no direction held it loses everything across; where it cannot jump it otherwise keeps falling
  unsteered once an update has asked nothing of it. A state that carries it in the ground's pose has it come to rest
  across for an update that asked nothing once that state has moved it (`CrawlingState.ComeToRestAcross`), as this
  game's bomb jump does a ball thrown from the ground. Coming down at `crawl_bounce_fall_speed` or faster it bounces
  at `crawl_bounce_speed`, and on its next landing once more at `crawl_second_bounce_speed`, and is on the ground
  at the landing after; slower, it is on the ground at once, at rest across (a rest that, like any landing's, is
  not taken where a knockback takes the landing's place on the same update). Where it can jump, the jump is a rise
  cut short like any jump and steered by its own move values (`crawling_jumping`) for the whole jump, and landing
  with the jump held jumps again at once. Up leaves the low form, and so does the jump for a player who cannot jump
  in it. A game may take a low form that is in the air to be on the ground (`CrawlingState.TakeAsOnGround`): until
  it lands or jumps it rolls across by the ground's rule, may jump as from the ground, and goes on under gravity as
  it was, as this game's ball does when the spring ball is switched on or off in a pause; its first move that is
  not up and meets nothing leaves it falling from rest, in the air as any low form. A game that threw the
  player off the ground in the low form and kept them in its ground's pose can have them enter it again as they
  left it (`CrawlingState.ComeBackOffGround`): on the ground whatever speed they have, with the one move a throw
  off the ground leaves, as this game's ball does where a ceiling ends a bomb's throw. One let go while still rising
  enters it taken as on the ground (`CrawlingState.ComeBackRising`), as this game's ball does where its input ends
  a bomb's throw. One a game carried through
  the air can be entered in the air whatever lies under the player (`new CrawlingState(inAir: true)`), and falls
  from rest though the ground is within a pixel. The crawling state says
  whether what its input last asked of it changes how it goes (`CrawlingState.AskedAChange`: a turn, a jump of
  its own, or a roll begun from rest as on the ground), for a game that carries the low form along and gives it
  up as its input changes it: this game's bomb jump asks the ball it threw, once the ball's input is read again,
  and ends as the ball is asked for another pose, with no move on that update.
- **On the ground.** The player's body meets terrain in one way everywhere (`Player.BodyMoves`): sloped ground
  that holds things up by their middle holds only its middle column, and is no wall to it. A move across climbs
  such ground by up to `climb_per_pixel` for each pixel. A player with no
  speed up or down who is about to carry the leading edge of their body into sloped ground moves only the share of
  the distance each such slope lets through, counted in 256ths of a pixel with the finer part dropped. Once they
  have moved across, the state they are in presses them to the ground (`PressToGround`): down by as far as they set
  out to move across and one pixel more, stopping at ground. When nothing stops them they have walked off the floor,
  already that far down, and fall from rest.
- **In a liquid.** The player is in a liquid when the pixel row tested (their feet's, or their head's) lies below
  its surface line, not on it (`Player.IsUnder`). Their medium is found afresh each update, before they move. A
  timed change (a turn, a change of posture, a jump's gathering, a landing's settling) is counted picture by picture
  (`PictureCount`): the game gives how many updates each of its pictures is held, and each is held as much longer
  as the player's pictures are held as that picture begins (`Player.PictureHold`): by the medium they are then in
  (`"picture_hold"`), or out of any that holds them, by what clings to them; the first picture of a change of
  posture by the medium at the lowest row of the form it takes, reckoned from the player's middle where it is as the
  change begins (`Player.MediumBelow`). A change the player is in as they
  enter or leave a liquid so goes on from its next picture by where they then are. This game's Samus, with her feet
  under a liquid that does not hinder her, holds a picture that follows another no longer at all
  (`Samus.PictureHold`), and her stride's pictures are held by the same rule.
- **A game's other rules of movement.** The mediums the player moves in now are their own unless the game gives
  others of the same names (`Player.MediumsInForce`, copies made by `PlayerMedium.Copied`). The game says, each by a
  virtual of the player, whether a landing out of a state holds still while it settles, keeping the speed across, the
  dash and the momentum (`HoldsStillLanding`, through `StandingState.Landed`); how long each picture of a turn is held
  (`TurnPicturesFor`); whether a walk or a roll off a floor keeps the speed down it had (`KeepsSpeedOffFloor`);
  whether the low form's dash builds rolling (`DashBuildsRolling`) and its fall moves as its own jump
  (`FallsInLowFormAsInJump`); whether a wall jump goes on unsteered or is steered as any jump
  (`WallJumpGoesOnUnsteered`); whether a jump gathering itself listens to the input (`JumpGatheringListens`);
  whether a body that attacks ends the safety of an earlier hurt as an enemy touches (`AttackEndsSafety`); and what
  a block that pulls down pulls by, and the most it lets them rise at (`SandPull`). A rise may be turned into a fall
  as fast (`Player.HeadDown`), and a projectile's life cut short (`Projectile.EndsWithin`), what it has left read by
  its own rules (`Projectile.UpdatesLeft`); this game's power bomb, whose fuse is its own, is laid with a shorter one
  the same way (`PowerBomb.ShortenFuse`). Super Metroid Redux's physics, Heavy Physics and weapon cooldowns are options
  of a mod (#4859).
- A physics profile (#4859) is a mod whose `samus/samus.json` gives the player's values it changes and switches on the
  rules it names (`SamusRulesData`): rules the cartridge has not, each built once in the game where Samus does that
  thing (`Samus.Rules.cs`), with what each is made of (`SwitchedRules`), and off in the game's own data. The values and
  the rules reach her through the mods laid over the assets (`ContentLibrary.LayOver`), as every data file's do, and
  TAS SYNC sets a profile aside as it sets aside every mod that changes play. The player reads their values again
  whenever what is laid changes (`ContentLibrary.Layings`), and their weapons with them (`Weapons.ReadAgain`), so a
  profile switched, or TAS SYNC, holds at once. Super Metroid Redux is the project's own mod, `Mods/redux`, whose
  options are its physics, its Heavy Physics (laid over the physics where both are on) and its weapon cooldowns, which
  are the waits of her weapons' data: a weapon's variants are named (`WeaponVariant.Name`), so that a mod gives only
  the waits of those it changes.
- A player aiming straight down in a jump or a fall takes the form `aiming_down` where the game gives one, a
  smaller body, and the form of the jump or the fall again when they aim elsewhere and it fits. Aiming so, the down
  direction pressed afresh takes the low form in the air where they may take it (`Player.TakeLowForm`), before
  anything else the input asks, as the cartridge's aimed-down jump and fall morph.
- **A jump held a little early.** Where the game sets `jump_buffer_updates`, a jump that has been held for fewer
  updates than that as the player lands on their feet, or as a turn on the ground ends, counts as pressed afresh on
  the next update (`Player.JumpPressed`, which every state asks instead of the input). A jump pressed on the very
  update of the landing is not counted. A mode that passes updates the player does not play tells them what is
  held on each (`Player.NoteHeld`, as this game's pause screen does): the jump goes on counting from where it
  stood. One that shows the player without playing them counts what is held on each such update
  (`Player.CountHeldWhileShown`, as this game's door does on its waits and its fades, where the cartridge draws
  her): the jump's hold goes on being counted as on an update of play, and what of the game's player goes on as
  they are drawn goes on then too (`Player.WhileShownUnplayed`), as this game's Samus's breath bubble's wait counts
  down, the cartridge's drawing pass counting it. A player who has stood since landing for as long as a landing takes to
  settle (`landing_pictures`) is given the same chance once more. How long a landing takes to settle may differ by
  the state it ends, which the game's player says (`SettlingPicturesAfter`, asked by `AirStance.FallAndLand`).
- A wall jump leaves the wall with the player's own speed across at rest (a dash and momentum kept) and the way
  they face unchanged, gains speed by the wall jump's own move values whether or not a direction is held, and lasts
  for as long as the jump is held; let go, it carries on as a jump. The engine does not find the wall: the game's
  player says when one is within reach (`wall_jump_reach`) and enters the state, as this game's spin does.
- **A knockback** interrupts: it takes the player when they have next moved. It throws them away from the hit,
  facing as they were, for as long as the player's knockbacks do unless whoever knocks them back says how long.
  The side a hit comes from is where it is, when it says (`Hit.At`, a shot's own place, compared with the player's
  in whole pixels, the player thrown right when level with it); else behind the way it was travelling
  (`Hit.Direction`, which an enemy's touch sets by where the two stand in whole pixels).
  The throw is a thing of its own (`Throw`, `Player.Thrown`), not a state: while it lasts it moves the player in
  place of the state they are in (`PlayerState.Step`), and that state goes on otherwise. A player held still
  (`PlayerState.HoldsStill`, as one taken hold of is, and this game's Samus while her reserve tanks refill her) is moved by it no further, while its time runs on, as the
  cartridge's count of a knockback goes on at every update's end, though not past its last update: that one waits
  for the player to be let go, as the cartridge's knockback still makes its last move once she is free
  (`Throw.CountHeld`). It does not start from
  rest: whatever speed across they had goes on changing by the usual ground rule with the throw's own move values
  and carries them the way they are thrown, a dash still on top and that way too, even with their own speed at
  rest (`Player.MoveAcrossAt`). It rises by the medium's knockback speed under
  gravity with no turn at its top, unless it is kept low: they are pressed down by as far as they move across and
  a pixel more each update instead. A floor or ceiling stops the speed across and the rise, not the throw, and
  leaves the player adrift for what is left of it (`Player.Drift`), drawn down with no fastest fall. When
  its time is up they fall from rest, and whatever the input asked that update is dropped; for the rest of that
  update the player says so (`Player.ThrowRanOut`). A knockback that arrives
  while a throw is under way does not begin again (`Player.Admit`, `Throw.Renew`): the throw takes the new one's way
  and its time from the start and goes on as it was, with no new rise, the player in the state they are in. One asked for outright (`Player.KnockBack(from, updates)`) renews the throw at once, whatever the player is doing, where one that comes with a hit waits as any interruption does; its time is counted from after the player's next movement, as a fresh one's is, so the renewed throw is given an update more for that movement: this game's Mother Brain's push renews it so on every touch, and leads the view backward through the same updates, as the cartridge's does.
  - *An upright player* is put in `KnockedBackState` for it, out of their control. The state is entered in the
    upright form, fitted as any taller form is: where that does not fit they are not knocked back, are put in
    whatever form the fitting answers with, and the knockback goes on waiting for as long as it would have lasted,
    beginning the shorter for its wait on the first update the form fits. Each update they are made
    steered again and their momentum ends; the throw is low if they were holding the way they face as it began;
    and after it they are set down for one update (pressed down once more) and stand if that met ground, or left
    their feet in something that holds them up as a fall's landing does, or fall from rest. Leaving that state
    ends the throw.
  - *The low form* is thrown as it is, in its own state (`Player.Admit`), always upward, by its own move values:
    of the ground or of the air by the pose it had as its input was asked on the update the throw begins
    (`CrawlingState.WasInTheGroundsPoseAsAsked`), so one that rolled off a floor on that update is thrown in the
    ground's pose, as this game's ball keeps through a knockback the pose it had; thrown so, it answers its input by
    the ground's poses, rolling as asked and coming to rest across when nothing is asked. It goes on being asked its input, so it turns, rolls on, jumps where it can and may leave the low form, and
    the throw goes on carrying whatever it becomes, by the move values that state names for a throw where it names
    any (`PlayerState.MovesWhenThrown`: a change of posture, by `changing_posture`, and every state that steers
    by one set of move values, by that set, so that one who stands still gains nothing across) and otherwise by
    those the throw began with, as the knocked-back state and the low form are. A state told it is thrown notes it (`PlayerState.OnThrown`):
    the low form forgets its bounces as the throw ends and not before, so one left in the middle of a throw is
    still left in the middle of its bounce; and one that lasts a time of its own goes on
    counting it (`PlayerState.WhileMovedInItsPlace`: a change of posture, and a jump's gathering, at whose end the game's
    player is told as at any other). The low form and the jump answer there too what their input asking nothing would have them do of their speed across,
    once the throw has moved it and but for the throw's last update, as the cartridge's ball does, keeping through a
    knockback the pose it had as the update it was thrown on began: thrown in the ground's pose it loses everything
    across after each move, so that it goes across by the throw's gain alone, and its first move after the throw is
    not pressed down. The state is told as the throw runs out and leaves the player falling from rest
    in it (`PlayerState.OnThrowOver`): a change of posture that falls in the air goes on in the air from then, as this
    game's Samus, knocked back in the ball and unmorphing, is moved by gravity through the rest of her unmorph as the
    cartridge's knockback's end leaves her.
  - A game's player is told as a throw begins (`Player.OnThrown`). Being put into a state from outside
    (`ChangeState`) ends a throw.
  - A game may have something of its own move the player in place of their state the same way
    (`IMovesInStead`, `Player.MovedInsteadBy`), for as long as the game keeps it there: the state goes on being
    asked its input and may give way to another, which it goes on moving in place of, and a state's own time goes
    on as under a throw (`PlayerState.WhileMovedInItsPlace`, which a standing turn counts its pictures in too). A
    throw moves the player ahead of it, and being put into a state from outside ends it. It may answer with the
    state its movement puts the player in. This game's Samus is moved so by a spark's windup a suit's light was laid
    over (`WindupBeneathAPose`), as below.
  - A game may hold the player's own movement still (`Player.HoldsOwnMovement`): their state answers their input,
    changes of state and form among it, but neither its own movement nor anything else's in its place runs, and they
    stay where they are with the speeds they have, the state's own time going on as under a throw
    (`PlayerState.WhileMovedInItsPlace`), so a change of posture still finishes; a throw still carries them. This game's Samus is held so while
    her X-ray scope holds time still about her own control (X-Mode, below), as the cartridge's frozen time skips her
    ordinary movement and runs her poses.

  Some states hold an interruption off (`HoldsOffInterruptions`:
  the turns, the changes of posture, a jump's gathering, and standing on the update a landing's settling ends of itself); it waits, and a knockback that waited is shorter by as long as it waited
  (`StillInterrupts`). An interruption has waited an update for each update that begins with it waiting
  (`Player.BeginUpdate`): so has one asked for only once the player had moved on an update, as by a shot that hits
  them after their movement, which is taken on the next and is an update shorter than one a touch gave them
  before they moved. A knockback does not happen at all when the input asks for a state that holds time still from
  the moment it is asked, as this game's X-ray scope does: the cartridge starts none while time stands still.
  An interruption may also wait out what the player is doing (`PlayerState.WaitsOut`, asked of it once it still
  interrupts): it stays waiting, as one held off does, as this game's bomb throw in the knockback's pose waits for
  the knockback's throw to run out and is taken as she is set down after it, the cartridge's bomb request waiting
  behind the knockback in its hit handling. What a game's player asks of their own may defer to a knockback waiting
  to begin (`Player.KnockbackWaits`), as this game's bombs throw Samus no more once one waits: the cartridge's
  knockback clears the bomb's request as it begins.
- A state names the form it is entered in (`PlayerState.EntersIn`), and the player fits it first (`FitForm`):
  where it does not fit the state is not entered. A wall jump is one of them, and is not begun at all where its
  body has no room (the game asks what the fitting would answer, `Player.FormAnsweredFor`, a question that meets nothing: a block that hits whoever meets it, as a spike does, hits a body fitted against it only as a state's form is really taken, and of a state entered as an update ends the knockback then waits for the player's next move): the player goes on as
  they were, with no sound of a launch; and where this game's fitting answers with the crouch, blocked above and
  below, she is put in the crouch, with no launch.
  A taller form that has no room leaves a crouching player in the plain crouch, their aim level for the update:
  whether the input asked for it (`CrouchingState.Asked`) or a state from outside did (`Player.Admit`).
  A state's movement may go on moving the player once they have begun to die (`PlayerState.MovesOnWhileDying`): the
  state is kept beneath the dying one, not left, and its move alone is played until it would hand over to another
  state or the game playing the death ends it (`DyingState.EndMovement`). This game's shinespark and grapple swing go
  on so through her death's last pass of play, as a knockback's throw does.
  A state may move the player in the first part of the update, before the enemies act, in place of the second
  (`PlayerState.MovesBeforeEnemies`): this game's grapple swing and its held poses do, and her grapple's line is
  played there too, before her weapons fire, as the cartridge plays the grapple's whole step in her input's part of
  the update, so that the enemies meet her where the swing has put her.
  A state may give way to what the input asks before the update's movement (`PlayerState.GivesWayBeforeMoving`):
  the player is then in the state asked for from the first part of the update, before the enemies act, and moves
  as it. This game's flight off a grapple line let go gives way so to a jump her input asks for. A state asked for
  may instead take the player as they stand (`PlayerState.TakesPlayerUnmoved`): the state they are in does not move
  them on that update, and the state asked for is entered as the update ends. This game's X-ray scope does, as it
  stops everything else from the update it is asked for on.
  A state asked for from outside whose form does not fit may go on waiting to interrupt
  (`PlayerState.WaitsWhenItDoesNotFit`), tried again each update until it is entered or says it interrupts no longer:
  this game's upright bomb jump does, as the cartridge keeps a bomb's request until her pose handling takes it or
  turns it down.
  A state about to interrupt is told what that update's input asked of the state the player moved as
  (`PlayerState.StillInterrupts`), and may give way to it: this game's upright bomb jump, having waited, is given
  up for good on an update whose input asks her for another pose (`Samus.AsksAnotherPose`: another state, another
  aim, or a taller form a crouch had no room for, `CrouchingState.RefusedTaller`), and what the input asked is
  done, as the cartridge drops a bomb's request already waiting when her input names a pose she is not in; one
  asked on that update, by a blast that comes after her input is read, outranks the pose the input asked, as the
  cartridge's bomb jump does.
  A form may also be taken outright in the midst of a state, or just before a state whose form it is
  (`Player.TakeFormOutright`), the middle kept or the feet: this game's Draygon lets Samus go standing where she is,
  and her shinespark's crash ends with her stood by her feet, each with no room felt for, as the cartridge sets those
  poses.
  A state may ask for its form unfitted (`FormAsked.Unfitted`):
  the body changes about its middle where it is, into whatever is there, as this game's crystal flash stands
  her up out of the ball.
- The effect left at the player's feet on landing may come from their data.
- The game's player is told as a shot of theirs ends where it is (`Player.OnShotEnded`: stopped by terrain, spent on
  what it struck, or run out): this game's Samus has a missile's or a super missile's explosion cut a longer wait
  between her shots to twenty updates (`Weapons.WaitAtMost`), as the cartridge's missile does.
- The game's player is told as a shot of theirs is launched (`Player.OnFired`), with the projectiles launched,
  which hold their numbered places by then (`Weapons.PlaceOf`): this game's Samus holds her own bombs off her for a
  count from each beam or missile fired, as the cartridge does, and starts a beam fired straight left a pixel
  further left, as the cartridge's check at the muzzle leaves it.
- The game's player is told as the room they are in is left, their shots still in it (`Player.OnLeavingRoom`): this
  game's Samus has each of her shot places keep the part of a pixel across of what holds it then, and the next beam
  fired straight left from a place that kept enough starts at the muzzle and not a pixel left of it, as on the
  cartridge.
- Facing and aim are separate values, never part of a state's name.
- Something that has hold of the player can ask what a hit would cost them as equipped (`EnergyLostTo`), make them
  wait before their next shot (`Weapons.WaitAtLeast`), and halve their speed across a number of times
  (`SpeedHalvings`).
- **Does not:** know any enemy, boss, room object or item by type. It contains nothing only Samus does.

**The body as a weapon.** A body power, while active, makes the player's own body deliver a `Hit` of a named kind
to whatever it touches: enemies, barriers and blocks alike. An enemy is struck in its own turn, as its touch is
tried against the player, and nowhere else; barriers and blocks as the player's update ends. The engine knows that a power is active, what hit it
gives, and that the player then takes no contact damage from an enemy, whatever the enemy makes of the hit, nor from
anything else that hit harms: an enemy's touch on a body that is an attack is the player's attack and not the enemy's.
What the enemies have launched is no part of this: while a power is active their shots do not land on the player,
and the body's attack strikes neither the shots nor those who launched them. The game says what makes each power
active, whether what a power harms makes no cry (`BodyPower.Quiet`) and shows the hurt for less (`FlashFewer`), and what follows each blow
(`Player.OnBodyPowerLanded`, told what became of it: here the contact's sound and the end of her invincibility after one that harms, and a charged spin's charge spent by any touch on an enemy). Nothing else treats the
player's body as an attack. An active power's hit is also delivered to the blocks in
the way of each move before the player makes it, so the body breaks what it can as it meets it and is not stopped by
what it breaks. A game may have a power clear its way by itself (`BodyPower.ClearsWay`) on an update when the body is
no attack on what touches it.

**Ongoing damage.** Damage that arrives a little every update (heat, a damaging liquid, spikes held against) is
not a stream of hits. Each source adds its amount to the player's ongoing damage for the update, naming itself;
equipment cancels sources by name; the total is taken off once, at one point in the update, with fractions carried
to the next. Enemies that take ongoing damage use the same mechanism. What the room's blocks and what carries the player give them to move by moves them in any state, by a move of their own where the state made none (and it is the way of the move made, the player's speed and what they were given together, that says whether ground or a ceiling stopped it: one rising by their own speed and pulled down faster lands, `Player.GoesDownUnderGravity`), unless the state says nothing from outside moves them (`PlayerState.MovedFromOutside`), as this game's shinespark does winding up and crashed. A damaging liquid harms the player while the lowest row of their body is under its surface, the test of being in a liquid at all, and not in a state that says it does not (`PlayerState.HarmedByLiquid`): held as they are, nothing of theirs plays, as this game's Ridley carries Samus down into his room's lava unharmed by it. A state may hold the ongoing damage that reaches the player in it (`PlayerState.HoldsOngoingDamage`): it gathers, and the first update in a state that does not hold it takes all of it at once, as this game's elevator ride does, the cartridge's ride leaving out the handler that takes Samus's periodic damage while a room's heat goes on adding to it. A state may play a part as an update of play begins, before the pause and what the update holds still are decided (`PlayerState.AsUpdateBegins`), and give way there to the state the whole update is then played in: this game's refill from the reserves gives its energy there, so the update that empties the tanks is played whole. While the player's state holds the room still (`PlayerState.Stops`, as this game's X-ray scope and refill from reserves do), the room does nothing to them: its blocks neither carry nor pull them, and the damage the update gathered is let go untaken, as the cartridge drops it while its time is frozen. A state may also hold things still from the moment the input asks for it (`PlayerState.StopsAsItIsAsked`), on the update that asks and before it is entered: what was played before the player was asked has been played and the rest of that update waits, as this game's X-ray scope holds the enemies from the update it is taken up on, and it lets go as the update after its closing begins (`AsUpdateBegins`), which is then played whole but for the room's opening, its liquid's move, which a state may say still waits on that update (`HoldsOpeningAsItGivesWay`). What a state holds still is said by group (`Stopped`): the player, the enemies, the player's own shots, what the enemies launch and leave, and the room. The scope holds every shot; the refill and a death hold the enemies and the player's shots but not what the enemies had launched, which goes on moving and counting, and strikes no one while the enemies themselves are held. On each update, for each thing of the room itself (its heat, its liquid) that does the player ongoing damage, the player is told so with its name (`OnRoomDamage`), which the game's player answers with its sound, at a priority of the source's own.

**Input actions.** The engine names the actions its standard states need: move in four directions (up and down
aim and crouch), jump, attack, and pause, confirm and cancel for menus, and the menus' own four directions (#4747). The menus read
their directions and never the player's: the player's directions are controls the player may put on any button, the
D-pad free for actions of play, and a menu's direction is always on its arrow key and its D-pad button and on whatever
the player's direction of the same way is bound to (`Options.ButtonsOf`), so nothing a player binds leaves the menus
without a way to move about them. Keys are put in Godot's input map; a controller's bindings are not: the devices
read the controllers themselves (`DeviceInputSource`), every read going through `ControllerInput`, which passes
through Godot's own state of each controller's buttons and axes, but for a controller the player made a layout for
(#4753, made on Windows only), whose state it gives through that layout (`LaidOutPad`): each control of the standard
controller from the button or axis of the controller that the player pressed for it, and nothing for what the layout
does not take. A layout is made by asking for each control in turn and taking the first button pressed or axis pushed
for it as Godot gives the controller, or leaving it out after five seconds (`LayoutCapture`, `ControllerSetup`), and is
kept in the options by the id of the controller's kind (`Options.Layouts`). An action is down while a key, a
controller's button or an axis pushed the deadzone bound to it is; the devices read each stick as one push
(`StickReading`, as `Options.Stick` says), counted past a deadzone measured round the middle and a diagonal only
within so many degrees of the middle way between two directions, and give the actions bound to the ways it reads
as. They read only the controllers read (`Controllers`, #4750): every one connected, but one Godot has no layout for
while one of the same maker and model has one, since Windows can offer one pad several times (an XInput controller
and plain copies). The game adds its own to the `GameDefinition` (here: run,
item select, item cancel, angle up, angle down, a button for each item, and arm; `Actions`). States read actions, never buttons; `InputSampler` turns buttons
into actions by the player's bindings: an action is given by the buttons bound to the control it is on (`Options.ButtonsOf`).
The page that gives actions their buttons reads the buttons pressed from the update's input as well
(`GameInput.ButtonsPressed`), and never the devices, so a replay plays it as a player does.

### Samus

This game's player: `Samus : Player`, in `game/samus/`. She is the engine's player controller plus what is hers.

| Group | Her states, added to the standard ones |
| --- | --- |
| On the ground | Moonwalking. |
| In the air | Spin jumping. |
| Abilities | Grappling, shinesparking, crystal flash, X-ray. |
| Done to her | Bomb jumping, drained, grabbed, shoved (thrown aside by Ridley as he leaves Ceres). What drains her goes through her own `Samus.PinInBeam` (Mother Brain's beam, which holds a crystal flash off beneath her pinned pose) and `Samus.LetFallDrained` (the giant Metroid's drain and the beam's end, under which a spark's crash or a crystal flash carries her on until her collapse). |
| Her weapons' own ways | A full charge with power bombs selected and just one of the wave, ice, spazer and plasma beams carried lets loose that beam's special attack (`SpecialAttack`, four lights that move about her by their kind). A full charge carried into the morph ball throws a spread of five bombs, higher the longer down is held (`Bomb` can be thrown). A shinespark's crash holds her while two echoes of her circle, and then lets them fly (`ShinesparkEcho`). |
| Appearing | Where a saved game is taken up from its map she appears (`AppearingState`, set by the arrival before play's first update): facing out of the screen, in no hands of her own, for 360 of her updates, her appearance's pictures playing through to the one they rest on (`appearing`) while her suit comes to its colours through the glow of the suit she wears (`loading_power` and its fellows among her glows). On the last of those updates she is her own again, standing in the front view (`StandingForwardState`) still shown as the appearance left her, until she is turned. A game saved at the arrival on Ceres does not. |
| Stopped by a wall | A wall she runs into leaves her in the cartridge's wall-stop pose (`WallStoppedState`; the engine asks the player what a runner stopped by a wall becomes, `Player.StoppedByWall`): she moves as she does standing, and her input is asked in an order of its own, in which a jump is always a plain one and walking backwards needs an angle action. Set down by an elevator, or let go by the light that puts a suit on her, she stands in the front view until right or left turns her (`StandingForwardState`). |
| Not in control | Facing forward where something puts her (in the gunship, on the pad that sets her down in Ceres), collecting a suit, refilling from reserves. The refill is put on top of what she was doing (`Player.CoverWith`), which is kept as it was and gone on in afterwards. |

- **The morph ball is the engine's crawl**, shown as a ball; the morph ball item switches it on, and spring ball
  switches on jumping while crawling. Wall jumping and crouching are the engine's, switched on for her. Her scene
  says so: crawling needs `morph_ball`, jumping while crawling needs `spring_ball`.
- **Her crouch and her ball.** Crouching out of a run at full boost stores a shine, as the crouch begins; the dash
  then slides her through the change and the first update of the crouch, and her boost lasts while the crouch is
  held aiming. A jump from a crouch with her arm level starts `crouch_jump_lift` pixels off the ground. In the air a
  press of down while already aiming down, or in a wall jump, curls her up. Nothing she presses is read while she
  changes into or out of the ball, or crouches down or stands up: the cartridge reads no input in those changes, though
  its tables list the attack with a direction as breaking out of the change out of the ball.
- **Her boost** is counted in strides of her run. The stride's ten pictures each last their own updates
  (`run_stride_updates`), or the dash's (`dash_stride_updates`), or, with the speed booster on, those of the stage
  of the boost she is at (`boost_stride_updates`); a run taken up afresh starts the stride again. Each stride
  completed with momentum and the dash held counts one off the stage (`boost_stride_counts`), and with none left
  the stage is done; at the last she is boosting. A dash begun partway through a stride reaches its first stage as
  that stride ends. Reaching the last stage asks for the echo, and the stride then counts down from, and starts at
  the pace of, the stage numbered by how many sounds the request found waiting; the fourth (`3`) when it was turned
  away; and with as many waiting as there are stages, none to count and a first picture of the pace the cartridge
  never wrote (`LeftoverStridePace`). A stride counted off a stage with none left takes the boost down a stage, with
  255 strides to climb back. Out of any liquid each picture of the stride lasts as many updates longer as she is
  slowed (`SpeedHalvings`).
- **Her liquids.** Her feet in lava end a run the speed booster has begun to boost, and its dash, whatever suit she
  wears. Her landing, on her feet or as a ball, leaves its dust and makes its sound only if it is a hard one or came
  down at other than a whole number of pixels an update. Her dust rises a pixel on each update it shows, its first
  among them: its timeline has a step for each update, each placed a pixel higher than the one before.
- **Her damage boost.** In a knockback, the jump and the direction behind her held together turn her that way and
  carry her off steered like a jump by the boost's own move values, with the speed and the rise the knockback gave
  her. What the input asks of it is the first of these that holds: the jump with left, then the jump with right,
  each keeping the boost when it is the way the boost carries her and otherwise leaving it, facing as she did, for
  a jump in the stance of steering that way; anything else leaves it for a jump with her arm at rest. When the
  knockback she left runs out her rise ends at once, and she flies on and falls. It holds off interruptions.
- **Her aimed crouched turn.** A crouched turn made aiming, up or on a slant, is given up on an update with
  nothing held: she is left crouched with her arm level, facing left whichever way she was turning
  (`Samus.Entering`). A crouched turn made with her arm level goes on.
- **Her jumps.** A jump from standing or a crouch is a plain jump whatever is held, gathered for one update; a jump
  from a run is a spin, and so is a turn on the ground while the jump and the way she then faces are held. The
  first pose of a plain jump aims as the press chose (`Samus.Entering`): from standing, up with up held, else
  diagonally up with the angle-up action, else diagonally down with the angle-down action, else level; from a
  crouch or a turn, level. A spin keeps her own speed across only while its top speed capped it this update, while
  she is reversing, or while the way she faces is held; otherwise that speed is cleared, and a dash still carries
  her. What the input asks of a spin is the first of these that holds: the attack pressed afresh straightens her
  out into a jump with her arm held out level, whatever else is held; the attack held with up, with down, with the
  angle-up action or with the angle-down action straightens her out aiming up, down, diagonally up or diagonally
  down; the jump and the way she faces held keep the spin; up, the angle-up action, the angle-down action or down
  straightens her out aiming so; the way she faces keeps the spin; the other way turns it (dash folded in, momentum
  ended, reversing). She is straightened out once the update is done.
- **Her stored shine** is spent as a jump takes up a stance aiming level with her arm at rest, aiming up or aiming
  diagonally up (`ShinesparkState`), and at no other time: as she comes out of a turn in the air into one; as the first pose of a jump from the ground has gathered
  (`Samus.JumpGathered`), so the update after the press, and not when that pose aims diagonally down; as such a
  stance is taken up within a jump; as a spin or a wall jump is straightened out into one where the taller body
  fits; and as a damage boost is left with her arm at rest. A jump from a run is a spin and spends nothing. Begun
  out of a jump, its first pose included, the windup starts `shinespark_lift` pixels higher, moved there whatever
  is above her.
- **Her wall jump** is from a spin only. A wall within `wall_jump_reach` on the side away from the direction held
  makes the spin ready from the next update for as long as `wall_jump_ready_pictures` last; ready, a fresh jump with the wall still
  there jumps off it, and that update she moves neither up nor down. A spin held steadily from the ground does not
  look for walls: it does once an update's input has asked nothing of it, or it has turned, or it came out of a
  wall jump. What the input asks of the wall jump is the first of these that holds: a press of down curls her up;
  the direction behind her makes it a spin that way; the angle-up action makes it a jump aiming diagonally up, the
  angle-down action one aiming diagonally down, the attack one with her arm held out level; the jump held keeps it;
  anything else lets it go into a spin, which keeps what the wall jump gave her across only as a space jump or a
  screw attack. The wall jump is heard as a landing, and as it begins it kicks up dust (`wall_jump_effect`) at the
  bottom row of her body, `wall_jump_effect_behind` pixels behind the way she then faces, unless her feet are in a
  liquid, whatever her suit. A wall jump that lands settles as a spin's landing does
  (`spin_landing_pictures`, by `Samus.SettlingPicturesAfter`) and is shown by the spin's landing pictures.
- **Her equipment** changes what a state does; it does not add states. Space jump lets a spin jump again. The suits
  cancel sources of ongoing damage and what liquids do to movement.
- **Her run's one pixel.** As the cartridge does, a run about to be taken up in a pose she is not already running
  in first moves her one pixel on, the way she was headed: as a run starts, each time her running pose changes (her
  arm coming out after a shot, her aim going diagonal or level again: "arm pumping"), and on each update she runs on
  with nothing asked of her. A wall in that pixel stops the run and she stands against it. It is hers alone, so it
  is in `Samus.Entering`.
- **Moonwalking** walks her backwards by its own move values while the attack and the direction behind her are
  held. A jump turns her (the engine's turn), and the turn becomes a spin jump while the jump and the way she then
  faces are held; with the attack let go she turns, with the jump if it is held; steering the way she faces she
  runs; walking off a floor she falls facing the way she was going. A turn made with the jump that runs out leads
  to a spin with no jump begun (`SpinJumpingState.Start.Adrift`): she is adrift in the spin's smaller body, cannot
  space jump, and is drawn down with no fastest fall until she lands, which is the cartridge's moonfall. A hurt
  that knocks her back out of a moonwalk turns her to face the way she walked (`Samus.Leaving`), and the view,
  which in the moonwalk leads the way she faces, leads through the knockback as it does behind anyone knocked back.
  Every turn out of a moonwalk hands a shot to the next update's firing, whatever is pressed: on that update the
  turn, which cannot otherwise attack, plays the attack (`Player.AttacksNow`) for the beam alone (not for the hyper
  beam, which takes no handed shot), and the shot leaves the way the moonwalk aimed and from that way's muzzle
  (`Player.AimDirection`), not the way she now faces, raised by the height of the turn's look for the moonwalk's
  aim; the turn made with the jump has a look of its own and heights with it (`moonwalk_jump_turn`). A beam that
  charges lets its charge go at once, as for the shot a jump's pose is handed on a fresh press of the attack.
  Unfired, the handed shot is lost. With the grapple beam selected, a fresh press of the attack on that update fires
  the line from a pose that aims nowhere, which gives it up at once: it ends on the next update, heard as any line's
  end (`SamusGrapple.FireAimingNowhere`). Every turn out of a moonwalk aims as the moonwalk did before that update's
  input, as the cartridge's turn takes its pose from the moonwalk's.
- **Her aim in the air.** An aim straight down stays, with nothing held or only the jump, until a direction,
  another aim or the attack is asked; her body is compact for as long (`aiming_down`). Thrown upright by a bomb she
  aims as in a jump, keeping her jump's pose, and input that ends the throw leaves her in the jump aiming as it asks. Coming down so she lands
  aiming level from the landing's own update (`Samus.OnLanded`), as the cartridge's plain landing does.
- **Her aim on the ground.** Running with a direction held she aims level or diagonally, never straight up; down
  aims diagonally down only with a direction held. Standing with both angle actions held she aims straight up and a
  direction the way she faces does not start a run. Crouched, up does not aim: a press of it stands her up with her
  arm level, and she aims up once she has stood; only both angle actions aim a crouching Samus up, and while both are held the way she faces does not stand her up. Settling from
  a landing she came down aiming up or diagonally in, she keeps that aim while nothing is held that the landing
  answers (no direction, no aim, no fresh jump or press of down; the attack alone is nothing to it), and stands
  aiming so as the settling ends: the standing state is then not asked at all (`Samus.KeepsLandingAim`), as asking
  it would lower her aim. A press of down crouches her before the moonwalk or the aim of both angle actions is tried.
  Out of a moonwalk, a fresh press of down crouches her with her arm level, whatever angle is held, as it does out of
  a run.
- **Her weapons:** the beam, whose switched-on properties (charge, ice, wave, spazer, plasma) combine into one
  `Hit`; missiles, super missiles, bombs, power bombs; the special attacks.
- **Her body powers:** screw attack while spin jumping, speed boost at full run, the shinespark, and a charged
  spin. Each update's movement says anew which are at work, and they stay so for whatever touches her until her
  next update; the speed boost's is at work on what touches her from the update after she reaches full boost, on
  each update whose movement steps her dash (`OnDashStepped`), and on the blocks in her way for as long as she is
  boosting, whatever her movement, as the cartridge's enemies and blocks each read their own of the two.
- **Her own children:** `SamusGrapple`, `SamusXray`, `SamusVisual`, `SamusFlare`, `SamusSuitLight`.
- **The light that puts a suit on her** (`SamusSuitLight`, her data's "suit_light") is a part her scene must have. It
  is stepped once on each update of collecting a suit (`CollectingSuitState`) and shown as her update ends; on an
  update it is not stepped it shows nothing. A suit collected in a crystal flash or a spark's windup is laid over it
  (`Player.CoverWith`), as the cartridge's suit leaves their movement in place and runs none of it: the flash goes on
  where it was once the light is out, in the front view; the windup goes on beneath the poses she is let go in, in
  the front view, moving her in their place, which is not at all (`WindupBeneathAPose`, `Player.MovedInsteadBy`),
  while her input turns, stands and runs her where she stands, until it runs out and launches her straight up with
  no gain (`ShinesparkState.LaunchedOutOfAWindupBeneathAPose`: the light leaves at nought the words the windup keeps
  its gain in), or until she is put out of her own control, as by the scope, or thrown by a bomb. A bomb's throw out
  of the front view, which faces neither way, faces her right (`BombJumpingState.OutOfTheFrontView`), as the
  cartridge's throw faces left only out of a pose that does. Collecting a suit lasts until the light has gone out, and the suit is
  first seen on her on the update the light shows it, as the cartridge's pickup has no length of its own and ends
  with its light. It adds its colour over everything of the room, in rows counted from the top of the screen: after a wait
  a one-column beam reaches in from the top and the bottom until its halves meet; it widens evenly, then by rounded
  sides (an oval about its middle line) to the whole screen while its colour whitens; the suit is shown; it closes
  from the top and, a line less, the bottom while its colour settles to the suit's; and its middle line narrows from
  both ends, its left edge carried round from the row's last column to its start on the first narrowing, until that
  edge reaches the column the pickup lets her go at.
- **The flare at the end of her arm cannon** (`SamusFlare`): while she holds a charge, a glow and two rings of
  sparks, each on a timeline and a count of its own, drawn in front of her from the pictures of the beams she has
  switched on and in her colours. It starts as the charge does, shows from the updates her data gives, moves on by
  her updates whether or not the charge's count does, and is hidden, still moving on, while her pose does not hold
  her arm out (`Samus.HoldsArmOut`). It lies where her data places it by how she stands, faces and aims
  (`Samus.FlarePoint`), raised as a shot's start is; its sparks are the right-facing set, mirrored as she faces left (the
  cartridge's left-facing set is the same pictures mirrored, drawn in other colours; the owner, 2026-11-30: "The right
  facing one is better"), and moonwalking the other way's, as the cartridge's moonwalk poses face away from their aim. While her grapple beam is out it shows the glow alone, on a
  count of its own taken up where the glow loops, where the line leaves her (`Samus.GrappleFlarePoint`), which is
  also where the line is laid from; the charge's flare neither shows nor moves on meanwhile. With the hyper beam on
  it counts every part back instead, through its timeline's steps as written and no further than the first, the
  fast ring in front: from each part's last step after a hyper shot, and otherwise from where each part stands, as a
  charge kept through the gift of the hyper beam is. Its fast ring stepping back onto its first picture ends the
  count (`Samus.FlareCountedBack`). From a hyper shot until then her charge reads as past every count to every rule
  of hers that asks of it (`Samus.ChargeReaches`): the charged spin, the morph ball's cancelling of a charge and its
  spread of bombs, the charge's sound asked for again, the shinespark windup's cancel and the door's passage; and a
  charge kept through the gift is gone as the count ends.
- **The X-ray scope starts** (`Samus.ScopeStarts`) with the scope chosen and the run action held, from a Samus who
  stands, runs, crouches or is stopped by a wall and was so as her update before ended as well. Once started it
  takes its opening updates before the run action is looked at at all (`XrayWarmUpUpdates`); the first update after
  them that finds it held looks through a cone no wider than a ray, which opens from the next. Once the run action is found
  let go it holds her and the room its closing updates more and lets go on the update after
  (`XrayClosingUpdates`). It does not start
  while she settles from a landing (`StandingState.IsSettling`), while she moves up or down, with her grapple beam
  out, while a power bomb's blast is under way, or while something that has hold of her withholds it
  (`Samus.ScopeWithheld`, which the giant Metroid sets for as long as it drains her). A refill from the reserves
  leaves her pose as it was, so what it covers (`Player.Covered`) is what "was so" asks after.
- **The scope's beam runs its own course** (`SamusXray.StepBeam`), stepped as her update begins whoever has hold of
  her: it warms up, is looked along while the run action is held (`IsLooking`, which alone lets the X-ray state
  swing the cone), closes once that is let go, and then finishes (`Finish`), which puts the scope away. The X-ray
  state (`XrayState`) only holds her while the scope does, and lets go as an update begins once the beam has closed.
  From its opening until it is put away the scope suspends the room's objects, its animations, its colours and what
  the enemies launch and leave (`SamusXray.Suspends`, `SuspendedGroups`), which Samus holds still through any state
  (`Samus.Stops`), apart from the time the X-ray state holds still, as the cartridge's X-ray disables them apart
  from freezing time. What the scope sees of the room's tiles (`Terrain.DrawSeen`) is drawn through a window shaped
  as its cone, at sight's own depth (`RoomDepth.Sight`), over every tile, the rock drawn in front of her too, since
  every hidden block is rock: drawn at her depth, the rock in front covered all it revealed (#4514).
- **G-Mode.** Her energy running out on the update she takes the scope up, the refill covers the scope; the beam
  goes on with its course beneath the refill, and as the refill ends she is her own again, at rest, with time
  running (`XrayState.LeaveBeamOn`). A beam that finishes with time running cannot end itself: it is stranded open
  (`SamusXray.IsStranded`, the cartridge's Reserve Mode, direct G-Mode), and the room stays suspended while she, the
  enemies and the room's liquid go on. Taking the scope up again only finishes that beam (`Samus.TakeUpScope`), as
  does time held again, by another refill; held on, the run takes the scope up afresh on the next update. What the
  scope suspended runs again from there within that update (`PlayingMode`), as the cartridge's second X-ray use
  re-enables them as Samus's input is read: a barrier told meanwhile takes up what it was told in that update's
  turn of the room's objects. A door
  takes a stranded beam away and leaves the room suspended (`SamusXray.LeaveRoom`, indirect G-Mode), which a passage
  between rooms holds too (`Room.StepForTransition`), until the scope is looked through and put away again.
- **X-Mode.** The scope taken up on the last update of a throw does not take her into its state: the throw's end
  outranks what her input asks on that update, as the cartridge's knockback's end outranks the scope's pose. Its beam
  opens holding time still itself (`SamusXray.HoldsTime`, its `TimeGroups` stopped with the rest), about her own pose
  and control: she answers her input in what she does but does not move (`Samus.HoldsOwnMovement`; a shinespark and
  the scope's own state move all the same, as each has a movement of its own on the cartridge), and fires nothing.
  Crouched or stopped by a wall her input is the scope's turn alone, as the cartridge's frozen time gives those poses'
  input to it: the way behind her turns her into the scope's state under the open beam
  (`XrayState.UnderItsOpenBeam`), and nothing else is answered, so a crouch is locked. The scope is not taken up while time is held still, as the cartridge's run handler admits it only while
  time runs. Run let go, the beam closes and finishes as time is held, which stands her up: a crouched body is left
  for the crouch and anything else for standing, taken outright with her feet where they were
  (`Samus.StandUpAsTheScopeEnds`), her speeds as they were, so that a jump taken in frozen time, which set its speed
  up without moving her, carries her up from there
  (https://wiki.supermetroid.run/X-Mode).
- **The Spacetime Beam** (Ice, Spazer and Plasma switched on together) is the owner's own design, not the cartridge's memory corruption (#4114): it works in any room. Its shots are of a class of their own (`SpacetimeShot`), which asks a session service (`SpacetimeTravel`) for the beam's travel as each is launched, on the press, and the service takes play over as the update ends. From the press everything stops (`SpacetimeFold`, a mode that keeps play beneath it and steps none of it, #4623) for a second at least, which always plays out whole: once it has and the beam is let go, the warp's load begins, so a press and its release are one warp (#4620); held three seconds from the press with the Charge Beam on, the world resets, the attack still held. The variant does not charge ("charges": false): the hold stands for its charge, and a hold carried through the reset fires nothing. Space tears about Samus from the press (`SpacetimePinch`, a child of hers, presentation alone): like a power bomb's pull, stronger and closer, growing larger and stronger over the warp's second, and charged on for the reset growing far bigger, the same tear on a greater scale. Let go, it warps her (`GameLoad.OfSpacetimeWarp`): to a room picked at random from the game's rooms (`GameDefinition.Rooms`), any but Ceres's, at a place picked at random where her body as it is lies wholly within the room and meets nothing solid, in the air or in a liquid alike (`RoomEntry.AtFoundBy`). Held to the reset, it resets the world (`GameLoad.OfSpacetimeReset`): the game begins again as a new game's does, but she keeps everything she carries, her equipment and every amount of it, Missiles among them, with all the equipment page switches switched off, so that she fires the plain beam and wears nothing (#4689, #4719), and comes down Ceres's elevator as at the game's beginning; that arrival is not saved, so the file stays as it was until she saves again, at the landing on Zebes or later. Every glitch beam is a beam of its own, its variant naming all it needs, stubbed as a copy of the shot it stands in for until built (#2712); their own looks are v1.3.0's. The Murder Beam (every beam switched on) is built for its charged shot: it stays where it is fired, a point gone by no view and met by no terrain, where a void torn in space shows (`murder_shot.tscn`'s `MurderBeamLook`, the Godot game's own look, #4622), meeting what it touches on every update and striking a target again each time it can be struck, for 200 (a variant may give its charged shot's damage outright, `WeaponVariant.ChargedDamage`, "charged_damage"), with every beam's kind; its plain shot stays the stub, as the cartridge's other Murder shots crash it. The Chainsaw (Wave, Spazer and Plasma) is built for its plain shot (`ChainsawShot`): still, it meets what it lies in as it is fired, a blue door opening, and from its next update on it is gone on any update no power bomb is exploding through; while one is, it strikes what it touches again each time it can be struck, for 150, with a hit of its own kind ("chainsaw"), which enemies take as a Super Missile (the extractor writes each enemy's reaction to it from its Super Missile's) and only a blue door's cap opens to; its size is the charged Wave shot's as that shot's animation plays (a timeline of its size cues), as the cartridge's Chainsaw plays that animation as its own (#4373); its picture at every step is the charge flare's starburst in the Chainsaw's colours, what the cartridge shows where it is fired (its own characters are uploaded blank, and its palette is Samus_Animate's code read past the beam palette table, which the extractor reads as the cartridge does, #4621), spinning like a thrown shuriken (`ChainsawSpin`, a node of its scene turning its picture about the picture's middle, the Godot game's own look, #4621); its charged shot stays the stub.
- **The grapple beam's end takes up pickups** (`SamusGrapple.TakePickups`): while the line is out, every pickup
  that has lain `PickupDelay` updates and lies within `PickupReach` pixels of the line's end, across and down, is
  collected (`Pickup.Collect`), judged as the pickup's own turn of that update would find it.
- **Her swing on the grapple beam** (`GrappleSwing`) is the cartridge's, not a weight on a string: a line of a set
  length turning about what holds it, its angle counted clockwise from straight up in 65536ths of a turn and its
  turning in 256ths of an angle step. She is put at the line's end each update, by the way the line runs and the
  way she faces, and the view follows that placement by no more than its cap; the ground is met only at the points
  along the line the swing tests. A block that holds the line holds it within itself where the line leaves it; an
  enemy holds it at its own place, and is held only on the updates she holds on. Its numbers and the places of her
  body are data (`GrappleSwingRules`, the group "swing" of the grapple's values). The swing is the line's
  (`SamusGrapple.Swinging`), begun as the line takes hold, and played in her input's part of the update. In her
  swinging pose (`GrapplingState`) she is nothing but the line's end, and her state plays the swing. The swinging
  pose is asked as the line takes hold, and is hers only if that update takes it: where a knockback's end gives her
  its own pose there, the line plays the swing on that pose, and her own movement then moves her on from the line's
  end, fast swings having the view follow slowly (`Samus.ViewFollowsSlowly`), as the cartridge's grapple speed keep
  does. Let go of there, she keeps her pose and the swing's speeds, the way she faces, and the flight off a swing
  moves her in its place (`GrappleReleaseBeneathAPose`, a `Player.MovedInsteadBy`) whatever her input makes of her
  pose, until the flight is over or she fires the line again. A line that takes hold swings her when she was moving up or down or it was fired
  upward, and otherwise holds her in place as she stands or crouches (`GrappleLockedState`); let go of a swing she
  flies by a movement of its own (`GrappleReleasedState`), begun on the update she lets go. The line itself
  (`SamusGrapple`) reaches out in tested substeps and ends on the update after it is given up or let go. What ends
  a hold by the line is done on that later update too, as the cartridge's teardown is, and she does not move
  meanwhile: a drop from a swing hanging still, which stands her, in the air too; the end of being held in place,
  which stands or crouches her as she was; and, against a wall, the drop as its window runs out, which crouches her
  aiming diagonally down, and the wall jump, which lets go of a charge she held. Only the flight out of a swing
  begins at once.
- **How she is shown.** `SamusVisual` plays the timeline named for her look, the way she faces and her aim, falling
  back to the look and facing, then the look alone; with "_low" after any of them while her energy is low. As her
  look changes, a timeline named `<from>_to_<to>_<facing>` is played once between the two if there is one (a
  landing, a crouch, curling up); with "_suited" after any of them while she wears the varia or the gravity suit
  (she faces out of the screen in another pose). Running, the timeline is not played by itself: its step shown is
  the picture of the stride play counts her boost by (`Samus.StridePicture`), so the stride shown quickens through
  the boost's stages as play's does. As the ball (her data's "ball_roll": the look and the ball's radius) the
  timeline is not played either: it is the ball turned clockwise through a whole turn, a step for each pixel of its
  round, its shading, outline and glint unturned, and the step shown is how far she has moved across while in the
  look, so the ball rolls without slipping, turns only as she moves and keeps its turn when she stops (#4322); a
  move to another room is no roll. Her pictures are written once, in their sheet's own colours.
  `SamusVisual` shows her arm cannon's cover too (her data's "arm_cannon"): with missiles, super missiles or the
  grapple beam selected, once what she has selected has stayed so for its updates (the changing one counted), it
  opens over three updates, a picture each, and with anything else selected it closes the same way back; it moves on
  every update she is shown, the ride of an elevator included. Each step of each of her timelines says where it lies
  from her place, the way it aims and whether in front of her body or behind it, or that the step shows none; it is
  in her colours, flickers after a hit, and is not shown on an elevator's ride or in her death.
- **The view's measure of her last move across** (`Camera.Speed`) is one pixel whenever the session's game starts
  afresh and its player is a new one (`GameSession.BeginAgain`, `Camera.TakePlayerAsNew`): what reads it before
  the view next follows a move, as a kicked Yard does, reads that.
- **Landing on Zebes after Ceres she is made anew** (`GameSession.RenewPlayer`, which a game calls between rooms to
  set its player up afresh partway through): a new player as the game definition makes one, carrying only what the
  one before carried (`Inventory.TakeAllOf`), her energy filled by the landing's load. Her speeds, a charge held,
  the safety a hurt left and what she had selected do not come with her, as on the cartridge.
- **How far a spin's pictures have got** is counted by her, not asked of her visual (`Samus.CountSpin`, as her
  update ends, where the visual steps the same pictures): how many updates she has been in a spin, and how many
  since a wall jump began, through the spin state it lets go into. A wall jump shows its launch and then, chosen
  once as the launch runs out by what is switched on and whether her head is under a liquid, the plain spin, the
  space jump's or the screw attack's (`WallJumpLook`: "wall_jump_spinning", "wall_jump_space",
  "wall_jump_screw"). Her spin's sound to ask for again (`SpinSound`) and the screw attack's glow go by these.
- **A crystal flash's blast is its power bomb's.** A power bomb whose blast ends tells her and waits; if a
  crystal flash begins she keeps the bomb, which goes on holding its place among her power bombs, and as the
  flash's rise is done the same bomb plays the flash's own blast from where she has risen to
  (`PowerBomb.BeginFlashBlast`, by its `flash_blast_reaches`): it sweeps the enemies as any blast does, strikes
  no terrain and offers no flash. With no flash the bomb leaves on the update its blast ended. The sounds a blast
  turned away are asked for again as it ends, once the flash has been offered and by what she is doing then; a
  blast that ends beneath a message offers the flash at once, by what was held on the last update she played, and
  asks for nothing again.
- **A crystal flash is upright where she is, and is no shield** (`CrystalFlashState`). She takes her upright
  form as it begins with no feeling for room (`FormAsked.Unfitted`), and with its body at once, rises two pixels an update for ten through
  whatever is there, and finishes for nine updates after the one that takes the last of her ammunition: three
  pictures, then standing, set down a pixel an update while she is off the height she rose to; she is let go standing
  (`StandingState`), in the air too, and falls from standing on her next update if nothing is under her. What a hurt
  left her is ended as it begins, as the rise ends, on every update of the taking and as it lets her go, so
  whatever touches her while her ammunition is taken hurts her every update; nothing knocks her back. Each kind of
  ammunition is taken until a countdown of its drains runs out, counted on the word the cartridge shares with a
  grip's struggles (`EscapeAndDrainCount`, this game's, `game/compatibility/`); one is taken on each drain whatever is
  left, a count taken past nought running on below it (`Inventory.TakeOneRunningBelowZero`). A grip she can struggle
  out of, as Draygon's claws are (`Grip`, `Samus.Seize`, `Samus.LetGoOf`), holds her whatever she does in it, a
  crystal flash too: her struggles are tried once she has moved, on the same word, so a flash begun in Draygon's grip
  goes on draining the kind it is on, and Draygon carries her until she breaks free. A flash locks what her input
  asks of her state (`Player.LockInputFromState`, `IsInputLockedFromState`): her state is kept as it is and still
  moves her by what is held. A flash cut short, as by her breaking free, leaves the lock, until its finish, the
  X-ray, an elevator or a bomb's throw lets her input ask again (`UnlockInputToState`), a throw runs out, as the
  cartridge's knockback gives her input handler back as it ends, or a jump buffer armed by a landing or a turn's end
  is taken (a landing that something outranks, an interruption or a carried knockback's end, arms none:
  `Player.LeaveLandingsJumpUntaken`). A bomb's throw cut short before her input is given back leaves the same lock
  (`BombJumpingState.Exit`), as the cartridge's bomb jump has taken her input handler: so a knockback that cuts it
  short gives her no damage boost until it ends (the knockback's way out is asked only while she is not locked).
  Thrown back by a hurt, she is thrown by a bomb in the knockback's pose (`BombJumpingState.ThrowPose.Hurt`), as the
  cartridge's bomb jump keeps its knockback pose: the throw's rise and move across are the upright throw's, she is
  asked as that pose is once her input is back (the jump and the way behind her carry her off in a damage boost), and
  a throw her movement ends leaves her in the pose to be set down as a knockback that has run out is.
- **Some of her states take their form outright** (`FormAsked.Unfitted`), as the cartridge sets those poses with no
  feeling for room: the damage boost (the jump's body, out of the knockback's), the grapple beam's swing (in a
  form of its own, `swinging`, shorter than the jump's, as the cartridge's swinging pose is) and its holding her in
  place and against a wall (whose bodies are hers wherever the line puts her; against a wall the crouch's, as compact
  as the cartridge's wall pose), the flight out of a swing (the jump's body, as the
  cartridge sets its release pose once the flight's first move is made in the swing's), Draygon's grab, Ridley's shove
  (the upright body, her feet kept where they were), the end of a grapple line that stands her where she is (the
  stand or the crouch, about her middle, so that a low body over a floor crouches a pixel into it, as the
  cartridge's `$9B:C8C5` sets the pose; `CrouchingState` and `StandingState` take `takenWhereTheyAre`), collecting a suit (the
  front view's body, before she is put at her place of the screen), and the front view (`FacingForwardState`,
  `StandingForwardState`, `RidingElevatorState`, `AppearingState`). The front view is taken about her middle where
  something puts her in it (Ceres's start, the landing on Zebes, a saved game taken up); where she turns to it
  where she stands (going aboard her gunship, boarding an elevator or arriving through its door, a demo that starts
  her so) she is also lifted three pixels unless the body she had was the front view's already
  (`Samus.TurnToFaceForward`, her own: the states in which she turns so call it as they are entered), as the cartridge's turn to face the screen does. An upright bomb jump
  and a shinespark's windup fit their form as a jump's is fitted: a bomb jump with no room for the jump's body is
  not taken, and with none above or below she is put in the crouch.
- **Some changes of her form take their body at once** (`FormAsked.AtOnce`, or `atOnce` given to `TrySetForm`), as
  the cartridge sets the size of those poses as it puts her in them, so that what meets her for the rest of the
  update meets the new body: a shinespark's windup, Draygon's grab, a Yapping Maw standing her up out of a spin or
  a wall jump, a crystal flash's start, the spin a moonwalk's turn runs out into with no jump begun, the jump's
  pose an upright bomb jump throws her in, the damage boost, the grapple beam's swing and its holding her in place and against a
  wall, the flight out of a swing, and collecting a suit; with crouching and curling up, which the engine's change of posture takes so. A landing, standing up, leaving the ball on the ground, a jump from the ground or from a crouch, a wall
  jump, an aim taken up in the air, a turn in the air and a knockback take their body from her next update, as the
  cartridge's do.
- **Leaving water in a spin** asks for her spin's sound again, right after the splash's own: the engine's player
  tells the game's as its feet have crossed a liquid's surface (`Player.OnSplashed`).
- **Lava ends a boosted run** as her movement is settled, before a change of state the movement met takes effect:
  the engine's player tells the game's then (`Player.OnMovementSettled`), so a fall her run met is taken up with no
  dash to carry her on, as the cartridge's liquid step runs after her movement and before her pose changes.
- **Her colours** (`SamusColours`) hold the colouring her suit shows and the colouring her beams show. Every colouring,
  her suits' own among them, is a change of the colours of her one set of pictures, named in `samus/colours.json`
  with every glow (`SamusGlow`: the colourings it shows in turn, each for so many updates, and the step it goes
  back to; `SamusGlowPlay` plays one whose colourings each hold for their updates); Her beams' colours are a colouring too, for the beams she has switched on, and colourings may be laid over it (a crystal flash's bubble and body): her pictures draw some of their colours from her beams', so these show on her over her suit's. `SamusVisual` shows her colouring on her picture and her echoes. Nothing tints her for a colouring her
  data has. What makes her glow keeps its own place in its glow and shows the next colouring in its turn.
  The same file's `cartridge` section is for an imported sprite sheet (#4757): for every colouring, by the ink of
  her sheets it colours, its colour and, where the cartridge reads it as it is from one of her palettes, that
  colour's address; the body pictures stored already coloured, with the colourings they show, and the colouring
  every other is stored in; and for every body picture the cartridge's pose and animation frames that draw it, by
  which such a sheet names its images. A sheet made for
  the cartridge rewrites those palettes from its own colours, and from these the game colours the sheet's pictures
  as the cartridge, so rewritten, would show them.
- **Her sprite sets** (`game/sprites/`, #4757, #4860): a sprite set is a mod (`Engine.Content.InstalledMods`), laid
  over the assets while it is switched on, and Samus takes up its pictures at once as the mods laid change
  (`ShownSettings.Apply`, `Samus.TakeUpSprite`). A sprite sheet made for the cartridge, imported on the title's MODS
  page, is made into one: `SamusSpriteImport` cuts it by SpriteSomething's layout (`SpriteSheetLayout`, the layout
  shipped unchanged with its licence) into each body picture the sheet draws, as the cartridge's poses draw it, and
  writes them, with her colours file coloured by the words the sheet writes into her palettes (`SpriteSheetPalettes`,
  SpriteSomething's rules), into the folder of a mod named for the sheet. The mod's colours file gives each colouring's
  colours of her body alone (`SamusSpriteColoursData`), laid over the assets' key by key, so the rest of the file is the
  game's as an update leaves it. Each picture carries a map of regions
  numbering every pixel by its ink, and her colourings give her body's colours ink by ink; a picture the sheet does
  not draw is the assets' own.
- **What colours her is chosen once an update** (`Samus.StepColours`), after she has moved and just before she
  is shown, from what she is doing, and set nowhere else while she is played. Each of her glows moves on while
  what makes it glow holds, and her suit shows the first that holds of: a drained Samus's glow in the hyper
  beam's colours (`DrainedState.Glows`), the flash of whatever drains her
  (`SetDrainFlash`), a hurt's flash, the shine's glow (the shinespark's, or the stored shine's), the screw
  attack's glow, the speed booster's, a shot's glow (a charged shot's flash, a hyper shot's glow) and a full
  charge's pulse; with none, the colours of the suit she wears, which is also all she shows while a suit is
  being put on. A crystal flash's colouring is laid over her beams' colours. This is the Godot design, not the
  cartridge's order of palette writes: which update a colouring shows on is presentation and is not matched.
  The stored shine's time is the shine's own (`CountStoredShine`), counted with its sound on every update but
  those the cartridge skips it: while a drained Samus glows, and the update a shot's glow ends. A
  hurt is counted the same way (`CountHurt`), just before her colours are chosen: a knockback or energy found lost
  after she is shown starts it, a flying shinespark holds it, and its count times her hurt's sound and the asking
  again of the sound the hurt cut short; her colours read the count it stood at for the hurt's flash. A family not yet moved here is a ticket, not a tint to copy.
  Some looks carry more than the state: the spin is `spin_jumping`, `space_jumping` or `screw_attacking` by her
  equipment; aiming level, a look may have pictures for how her arm is held (`Samus.HoldName`: `moving` in a
  jump steering the way she faces, `arm_out` with the attack held in the air or once held in a run); a turn in the
  air is `air_turning_jump` or `air_turning_fall`; the turn a moonwalk makes with the jump is `moonwalk_jump_turn`; swinging is `grappling_<n>` for the way the line runs from her, of thirty-two; the X-ray looks end in
  `_up`, `_raised`, `_level`, `_lowered` or `_down` for how the scope is swung.
- **Where her shots leave her** is data: `muzzles` and `grapple_origins` by stance, facing and aim, raised by the
  `shot_heights` of her look (and of her look and aim where an aim has its own); while she settles from a landing
  the height is the one named `landing`, and while a jump from the ground gathers itself (from its start until
  `Samus.JumpGathered`) the one named `jump_start`, as the cartridge's landing and jump-start poses have heights of
  their own; in the turn a moonwalk makes with the jump, the one named `moonwalk_jump_turn` (and its aims'). In
  the morph ball what she lays is
  laid where she is.
- **Her bomb jump** interrupts the ball. Its first update only sets the rise; then the ball rises out of her
  control, taking up the speed across it had when thrown to a side; a wall stops that speed and not the rise; the
  throw is over at the top of the rise or at a ceiling. A ball already being thrown is thrown afresh by another
  bomb.
- **Her bombs.** A bomb throws the morph ball lying against it when its fuse has `bomb_jump_fuse_left` updates left,
  and its burst strikes the block it lies in and the four beside that one. A power bomb's blast reaches as far on
  each update as its data lists (`blast_reaches`), and is felt heavy in the player's hands from the fuse's end for
  as many updates as it reaches out. It passes an enemy still in its own wait after a hit
  (`Enemy.IsSafeFromHits`), as the cartridge's sweep passes an enemy whose invincibility runs, the blast's own hit
  leaving it that wait; what is not an enemy it can hit again after `rehit_after` updates.
- **A special attack** is let loose while the attack is still held, once it has been held `special_attack_updates`.
- **A shinespark** gains the pull of gravity across each update up to its top speed; rising, its gain itself grows
  by gravity and it rises no more than `shinespark_most_rise` whole pixels an update. Its windup stops her and sets
  her rising, at rest, so that the view follows what she moved on that update as it follows a rise. It ends a knockback she
  carries as it begins (a throw, and what she carries of one she let a damage boost go with,
  `Samus.EndCarriedKnockback`; left to run out, the carried one keeps her on its last update in the state she is in,
  whatever her movement met or her input asked (`Player.StaysInStateThisUpdate`, which outranks both and leaves only
  a state's own end), and ends with her falling from rest, her feet kept where
  the body she began that update with had them when the form taken since is of another height); begun on the very update a knockback's time runs out, the throw's
  (`Player.ThrowRanOut`) or the carried one's, it is left standing, never counted down and open to hits, until a
  direction launches her, as the cartridge's knockback ending takes her movement back from the windup just set up.
  That ending leaves her falling from rest, and the flight out of such a windup is no rise of hers: her speed is
  held as a fall's, and the view follows the flight as it follows a fall.
  Each update of it that launches nothing lets her run's momentum go, as the
  cartridge's does: her boost ends then if she had momentum as the windup began, and her speed echoes are sent
  closing on her (`ShinesparkState.SendsEchoesOff`).
- **Hurts.** A hit from the room itself (a spike) has its own invincibility and knockback lengths. The low-energy
  warning is started once as her energy falls low and stopped once as it recovers. Her states that the cartridge
  refuses a knockback in hold it off, and it begins once she is out of them if its time has not run out: the turns,
  the changes of posture, the damage boost, every state of the grapple beam's hold (the swing, held in place by the
  line, and against a wall), a boss's grip, the shinespark and being drained; and, where the cartridge looks at no
  knockback at all until it lets her go, her appearance where a saved game is taken up (to its last update, on
  which the knockback is taken in place of her standing), the front view she is put in at Ceres's start and the
  landing on Zebes. Ridley's shove holds one off too, as its knockback pose refuses it.
- **A jump with the speed booster on** adds half the dash's whole pixels and all of its fraction to the jump's
  speed, each on its own with no carry, as the cartridge does.
- **Grabbed** is being seized and carried by something that still lets her aim and fire (Draygon; Ridley holds her as
  she is, below). The holder says how many fresh presses of a direction free her. How she holds herself is chosen by what is
  held, in the cartridge's order, and aims as its grabbed poses do: diagonally up or down, or level; struggling
  (a direction held without the attack) she cannot fire.
- **Shoved** (`ShovedState`) is Ridley throwing her aside as he leaves Ceres, and takes only her movement: she is in
  control, cannot attack (the knockback's look she is in does not shoot), and a knockback waits. As it begins she
  takes the upright form unfitted, her feet kept where they were; its first update chooses the side by where she is
  on the screen; from the next she is carried that way as a knockback's throw carries her (her speed across gained
  by the knockback's move values, a dash on top), falling five pixels an update, and each update after the first
  is steered again with her momentum ended. A wall ends it: met on the first update that carries her, it lifts her
  once more by what the first lifted her, as the cartridge lines her feet up with her pose before the shove; she is
  then set down as a knockback that has run out sets her down.
- **Drained** is what Mother Brain's beam and the giant Metroid leave her in. Whatever drains her puts her in a
  pose: pinned in the beam, on her knees, standing, frozen while she takes in the hyper beam, or released by what
  drained her (`DrainedState.Pose.Released`), which shows the release's place for its timer and then gets her up as
  a press of Up does. Let go from the
  beam (`DrainedState.Release`), she moves that update as a knockback that has ended (`KnockedBackState.MoveOnceOver`), as
  the cartridge pins her in its knockback's pose, and Mother Brain puts her back on her knees on the next. One let
  fall on her knees (`DrainedState.LetFall`) is held still through her collapse (`DrainedState.LetFallUpdates`) and
  then falls by herself, whatever else is moving her, as the cartridge's collapse hands her her fall. On her knees, Up
  gets her to her feet and back in control if she has the strength, and otherwise she sinks back. She can glow
  through every colour, slower as told. `DrainedState.GiveHyperBeam` gives her the hyper beam: the equipment
  `hyper_beam`, which nothing collects or switches, with charge, wave and plasma on and ice and spazer off, each
  lent where she does not own it, as the cartridge's gift equips them and collects nothing; her
  beam's data says what it fires while `hyper_beam` is on.

If something here turns out to be what any metroidvania player would do, it moves down into `Player`.

### Enemy (base)

The base is the engine's. One scene per enemy in `game/enemies/<name>/`, per boss in `game/bosses/<name>/`.

- **The base owns** what every enemy has: health, reacting to a `Hit` by its `Reactions`, being hurt and flashing,
  statuses such as frozen, dying, dropping from its `DropTable`, contact damage, and being stepped by the room.
- **The concrete enemy owns** its behaviour as a state machine, its position and velocity, its colliders and its
  visuals.
- **Does not:** read or write another enemy's state, depend on its place in any list, or reach into the player. If
  two enemies must cooperate, one owns the other as a child, or they share a link set when the room places them.
- **Its own count of turns** (`Enemy.Updates`), which what acts "every N of its turns" reads, starts at none as it
  is placed; play begun where another left off takes up the count it had, as the session takes up its count of the
  enemies' passes (`GameSession.EnemyPasses`).
- **Which enemies take a turn.** It is settled once, as the update opens and before the player's input, from where each enemy stands and where the view lies then, as the cartridge makes its list once a frame; through a door, as the enemies' pass begins. One that is always active, or frozen, does. Any other does while its middle lies
  within the view widened as the game's definition says (`EnemyTurnMarginAcross`, `EnemyTurnMarginAbove`,
  `EnemyTurnMarginBelow`), and to either side by the enemy's own half-width besides (its body collider's, which
  no pose reshapes; of one with no body, its solid's, or failing that its first hurtbox's, or its first hitbox's); the edges count as within.
  This game's are nothing across, eight pixels above and twenty-four below, which is the cartridge's window.
  An enemy may ask whether its place is inside that window now, whatever else has it take turns
  (`Enemy.IsWithinTurnReach`): one that is always active and yet is heard, or seen, only from inside the window
  asks so, as this game's Rio's dive is heard and its pipe bugs wait to be seen.
  On an update the enemies are held still, each that would have taken a turn still counts on the time it cannot
  be hit for, and does nothing else: the cartridge's pass goes through its enemies in frozen time and counts that alone.
- **Through a freeze.** A frozen enemy's behaviour is not played. What of it goes on all the same it says itself
  (`Enemy.WhileFrozen`, called in the behaviour's place on each turn that begins with it frozen and no hurt holding
  it, the turn that ends the freeze among them), as this game's Ki-Hunter's loose wings flutter on and its
  Metroid counts its escape; and it may end its own freeze at once
  (`Enemy.EndFreeze`), as a Rinka frozen outside its flight's window does.
- **Kills the room counts.** An enemy's death counts it among the room's killed (`Room.EnemiesKilled`), which a
  condition on so many kills reads, unless its kind leaves its death out of that count (`Enemy.CountsAmongKilled`),
  as this game's Rinka does: the cartridge's Rinka dies by a death of its own that leaves the count alone, so
  killing Rinkas opens no grey door.
- **An enemy replaced when killed** (`RespawnsWhenKilled`) is replaced by a copy of it as it was placed. As it dies
  it is told of that copy (`Enemy.OnReplacedBy`), so that a kind something of which its setup does not set afresh
  hands that on: this game's Beetom the way it last faced, and its Bull what is left of its guard against a knock.
  The copy takes its turns among the enemies where the one it replaces took them (`Room.GiveTurnOf`), not after
  everything that joined the room meanwhile: the cartridge brings such an enemy back in its own slot, so five
  Gamets killed and come back still take their turns leader first. The room's list of its enemies is in that same
  order (`Room.Enemies`), so what goes through them all goes as the cartridge goes through its slots: a power
  bomb's sweep of them, in reverse, reaches a Rinka come back in its own slot where the cartridge's does. The copy's wait after its drop is spent is the
  spent drop's own, one of what the enemies launch and leave, and is counted only on updates those play
  (`Room.SpawnLater`): held still under an x-ray scope, it waits. The count runs down as each update ends, and
  the copy joins the room on the update it is due as what the enemies launch and leave take their turns, after
  them, as the cartridge's spent drop rebuilds the enemy among its projectiles: a power bomb's blast still
  sweeping finds it on that update.
- **A hit carried onto another enemy.** An enemy may be given what a hit left of another, or of a part another keeps
  to itself (`Enemy.TakeAftermath`, a `HitAftermath`: the shake, the time of not being hit, the hurt flash and the
  status, each with its updates), or be taken out of the room at another's word with no death (`BeTakenOut`). This
  game's Dragon does both to the enemy its room lists after its wing, when a power bomb's blast strikes the wing: the
  rooms' generator tells it which enemy that is (`ListedAfterWing`).
- **An enemy's turn.** The room steps each such enemy once an update. Its timers move on; then, unless it could
  not be hit as its turn began (lately hurt, the update that ends that too), its hits are settled, before it acts
  and where it stood before moving: the player's shots are tried against it, each where the shot stands, in the order of their places (`Weapons.InPlaceOrder`: by pool as the weapons first name them, then the lower place first), until one is answered, by being ignored too (an enemy answers one shot on a turn; not on the first turn it ever takes, which has shown nothing yet to be hit or to touch with), and then
  its touch against the player (not while a freeze holds it, and not while the player is still safe from a hurt: the touch is
  not looked for then, so nothing an enemy does on touching them happens, as this game's Kraid's arm does not
  knock Samus back). An enemy a part of which meets shots at a moment of its own
  turn has them tried against it again then (`Enemy.TryPlayerShotsNow`) and says in its own answer which parts answer
  when, as the armour of this game's Ridley's tail does once his tail has moved, and this game's Mother Brain's brain,
  an enemy of its own after her body on the cartridge, once her body's turn is over. A shot an earlier try of the turn
  spent on the enemy is tried again then too, as the cartridge's later test does not ask whether a shot is spent. Then it behaves, unless a status or its hurt stops it, and
  its timeline moves on, unless it is frozen: a hurt holds the behaviour and not the timeline. What of it goes by
  where its timeline has left it then takes its place (`Enemy.AfterTimeline`), as this game's Mother Brain's head, an
  enemy of its own after her body on the cartridge, is placed from where her body's timeline has moved it. A hurt holds it
  from the turn the hit lands on; its flash runs down a step at the end of each
  turn, before the turn is shown, and the hurt lets go when less of the flash is left than the game's
  definition says (`EnemyHurtEndsAtFlashLeft`: this game's is eight).
  A status's time is counted after the hits, and not while a hurt holds the enemy; the turn that finds the time
  run out, or finds that the status no longer lasts (`GameDefinition.StatusLasts`: this game's frozen enemies thaw
  once the ice beam is switched off), is still held by the status, which ends with it. Being frozen ends the
  hurt's flash. The player's shots do not hit enemies as they move, an enemy out of view or asleep is not
  hit, and an enemy's body is no wall to a shot: an enemy stops a shot only by what it does when the shot hits it.
- **An enemy's part of the update's end.** An enemy with a part of its own to play once everything in the room has
  had its turn is an `IClosingStep`, as a projectile is ("When it hits", below): the room calls it after the shots
  have been tried against the player and one another and the projectiles' own closing parts, unless enemies are
  stopped, and only an enemy that takes its turn. What it launches there first takes a turn on the next update, and
  the last random number it finds is the update's last. This game's Mother Brain plays her brain there: its timeline
  and cues, her breath, and what shows it; her neck and where her head is are her turn's.
- **A shot that does it no harm** leaves what the enemy's data gives for that (`"dud"`: an effect where the shot
  is and a sound) and is spent: the enemy answers `HitResult.Dud`, and the shot is gone with nothing of its own
  left, where a hit merely absorbed ends the shot with its own ending. A projectile whose data says it stays through
  all it meets (`"meeting_target": "stays_through_all"`, as a shinespark's echo does) is ended by nothing an enemy
  answers, and is shown the dud again on every update it is met. A hit that comes of nothing with a place
  (the player's body, a blast) leaves none. An enemy whose class leaves its own, part by part, has no `"dud"`.
- **Colour and strength variants** are one scene with different data files.
- **An enemy's look by the room.** One the cartridge draws in colours of the room's own, a look for some rooms and
  another for others, has one data file with a set of its pictures for each look, its pictures' names holding
  "{look}" where the look's word goes, and the colours of its hurt, its freeze and any change of colours of its own
  written for each set; the room places it with the look its version draws it in (`Enemy.Look`), which the base puts
  in place of "{look}" in its timelines' pictures as it reads them (`TimelineSet.WithPictures`). This game's extractor writes which look each room's enemy population draws such an enemy in
  (`enemies/looks_by_room.json`), and the room generator places them by it. An enemy every room draws alike has no
  "{look}" and no look; one of which each data file serves rooms of one look is cut in that look (the Chozo statues).
  A room object of this game's that the cartridge drew as one of its enemies, and in colours of the room's own, is
  drawn the same way by a setting of its own (the morph ball eye's `Look`), its looks written into the same file.
- **What the base offers a concrete enemy** beyond the above: starting a timeline and acting on its cues, with a cue
  that starts another timeline taking effect in the same update; having a timeline begin where the step showing
  ends (`PlayAfterStep`), so that the picture showing stays out its time, as this game's Yard turns round when it
  is touched, or once the picture showing has been held a given number of updates more (`PlayAfterHolding`), as
  this game's Ridley begins his turn an update later than his other timelines; marking its place in a timeline and
  resuming there;
  judging a hit itself (`TakeHit` can be overridden, part by part); keeping health part by part (`HealthOf` says
  which health a hit on a part is taken from); firing its data's shots; leaving effects and
  drops; moving by the shared `Mover` or carrying the player with it; flashing for a set time, and, for one that
  shows its hurt its own way, how much of the flash is left (`HurtFlashLeft`, as this game's Mother Brain times her
  brain's white and her shake by it); whether it is hurt (`IsHurt`, as this game's Phantoon answers a harmless shot
  that meets him hurt as he answers one that hurts); and asking whether the player rests against its solid.
- **An enemy's own visual** is its `ActorVisual` child named "Visual", wherever it stands among its visuals, so a
  part drawn behind the body can come before it in the scene; with none of that name, its first.
- **A boss is an `Enemy`.** One scene. Its parts are child nodes with their own hurtboxes, and the boss decides what
  a hit on each part does. There is no boss base class.
- A part that comes off and then only falls or fades is an `Effect`. One that can still hit the player is a
  `Projectile`. One that can still be killed is another `Enemy`.

**Solid actors.** Any actor may have a solid collider, switched on or off. A solid blocks the player and can be
stood on, and a solid that moves carries what stands on it; that is the `Mover`'s job, the same for a platform, a
frozen enemy and a boss's back. Frozen is a status: the enemy stops, its solid switches on, and a countdown ends
it. The freeze holds its body (`Enemy.FreezeHolds`) while time of it is left: the enemy blocks and touches no one.
On the turn the time runs out its body is let go, no block and touching again, though it stands still until the
freeze ends on its next turn, as the cartridge's frozen enemy is solid and harmless only while its freeze's count
is above nought and wakes on the turn after. An enemy whose scene gives it no solid is given one by the engine for that status alone, the shape of its own
size (its body; where it has none, as one that never meets terrain, its first hurtbox, or its first hitbox), made as it freezes and taken away
as it thaws, so that no class going through its own colliders ever meets it: the cartridge's frozen enemy is solid whatever else it is, and no scene
has to say so. There is no special case for standing on enemies. A solid actor is solid to the player, unless the move lets it through as it meets it (`MoveOptions.PassesSolid`, told whether the move goes down: where this game's Samus has the rule, her body, attacking, passes a frozen enemy that is solid only while frozen, and its freeze runs out as she passes, `Enemy.Thaw`, `SwitchedRules.PassesFrozenEnemy`): an
enemy's or a creature's own move is stopped by terrain and by the solids that stand as part of the room (a door's
cap, a gate, an item's shell) and by no other (`MoveOptions.AmongBlocks`), as the cartridge's enemies meet blocks only.
A way out of the room is a wall to such a move as well (`MoveOptions.StoppedByWaysOut`, `CollisionWorld.WaysOut`, which
the room gives from its exits): on the cartridge a doorway's blocks are solid to every enemy and only the player passes
into them, so behind a door's opened cap an enemy finds a wall where the way out begins. A shot that moves itself
meets the ways out as a wall too (`Projectile`'s own moves against the room, as Ridley's fireballs stop at his room's
left door, #4648), as the cartridge's door blocks are walls to every shot. Nothing else is stopped by a way out unless
its move says so. The block an `Item` lies in is a wall to the same moves for as long as the item
lies there (`CollisionWorld.HoldBlock`, which the item calls as it enters the room and gives up as it is taken):
the cartridge's item blocks are solid to its enemies too, so a Waver turns back at an Energy Tank.
An enemy that does something when the player stands on it asks `Enemy.IsRiddenByPlayer(feetAbove)`: the two overlap
across, the player's feet are no more than so many pixels over its top, and the player's middle, reckoned as many
pixels lower, lies above its own, so that a rider sunk into its top rides still and one that close over it rides
already. How close is the game's to say: this game's enemies reckon her three pixels (`Riding.FeetAbove`).

**Shared movement.** Ways of moving that more than one enemy uses are components in `engine/actors/movement/`, each
moving its owner by the shared `Mover` and reporting what happened (hit a wall, reached an edge, landed). The enemy
decides what to do about it.

| Component | Moves its owner by |
| --- | --- |
| Surface crawl | Following the surface it is on, around corners, in a set direction. It can be started pressing any way across and down; one started pressing away from its surface turns about until it finds something to cling to. It can feel for its surface some way ahead of itself, so that it meets a corner early; its owner can ask which way it presses. |
| Hop | Jumping in arcs, with settings for height, distance and the wait between. A hop whose speeds come from a curve meets sloped ground that holds things up by their middle under its middle alone going up or down, resting against it, and not at all going across. |

Taking hold of the player (a Metroid, a Beetom, a Yapping Maw) is not a movement component. The enemy asks the
player to enter the held state, moves with them, and, where it is one that hurts by its hold, adds ongoing damage
while it holds (a Yapping Maw only holds: its touch on the cartridge takes hold of her and does nothing else). The
held state keeps what the player was doing as they were taken hold of (`HeldState.Was`), and this game goes on
showing Samus so while she is held. A hold that stops her outright, as the cartridge's stationary lock does (the glass
tube's, Mother Brain's, Ridley's, a Chozo statue's hand), shows her still (`HeldState.ShownStill`): nothing of her
pictures plays until she is let go (#4595); a Yapping Maw's, which only locks the player out, does not.

The old code shares almost none of this, so each must be worked out from the enemies that use it, not lifted from a
shared routine. A movement no enemy uses any more is removed.

### Projectile (base)

- **Owns:** its position and velocity, its side (the player's or the enemies'), the `Hit` it delivers, its
  lifetime, its collider and its visual.
- **Manages:** moving, hitting what it meets, and removing itself. It can be shown a change of colours
  (`IRecoloured`), which its visual shows: this game shows Samus's colours on a shot as she fires it, and on the
  effect and the burst the shot leaves as it ends (an `Effect` can be shown a change of colours as well), so that
  the opening's flashbacks show her missiles and their blasts in the opening's own colours.
- **Does not:** decide what its target does about the hit, or know its target's type.
- **When it hits.** The player's shot delivers its hit as it moves, to whatever it comes upon but an enemy or an
  enemy's shot: each enemy tries the player's shots against itself in its own turn ("An enemy's turn", above), and
  the room tries the player's shots against the enemies' shots, each of the enemies' in turn against each of the
  player's where they stand, at the end of its update, after the enemies' shots have been tried against the player.
  The two meet when they stand in the same square of the room, squares of `GameDefinition.ShotMeetingSquare` pixels
  counted from its top left corner, whatever their sizes: a shot just over a square's edge passes the other by.
  What the enemy's shot makes of the hit is its own; the player's shot is only marked spent, and goes on its own
  next step with nothing left behind, and one that passes through what it meets is not even marked. A projectile
  of its own class that meets no shot of the other side says so (`Projectile.MeetsShots`: this game's bombs). One
  that an enemy's answer has spent on that update is still tried against their shots, as the answer only marks it
  and it lies there until its own next update, unless its class says it is not (`Projectile.MeetsShotsWhenSpent`:
  this game's super missile is while it has its second point, a shot of its own on the cartridge that the enemy's
  answer leaves whole).
  A projectile with a part of its own to play there, after both, is an `IClosingStep` (as one with a part in the
  update's opening is an `IOpeningStep`): this game's power bomb grows its blast as the update opens, strikes the
  terrain along the blast's border in its own step among the player's shots, and lands its hit on what the blast
  reaches as the update ends. An enemy's shot does not hit as it moves either:
  it moves, and the room tries each enemy's shot once, where it then stands, at the end of the room's update, after
  the room's objects have played (and so after a message that suspended the update). The room first asks the player
  once whether any is tried at all (`Player.BeginEnemyShots`: none once the player is dead or dying, and a game may
  say more), and tells them when all have been (`EndEnemyShots`); whether a hit is shrugged off for a hurt a moment
  ago is the player's to say (`ShrugsOff`: while invincible, unless the game says otherwise). Samus says no shot is
  tried while she is invincible as the trying begins or while any of her body's powers is at work (speed boosting,
  shinesparking, screw attacking or spinning charged), and that once it has begun every shot that overlaps her lands, as the cartridge reads her
  invincibility once for them all.

How a projectile behaves is settings, not code:

| Setting | Choices |
| --- | --- |
| Meeting terrain | Ends; ends and delivers its hit to the tile; passes through; passes through and still delivers its hit to each tile it crosses; bounces. |
| What of it meets terrain | Its whole body at every pixel of its way, stopped by anything solid in it and by the room's edge; its middle point alone, once for each way it moves, where the move ended, so that a fast one passes what it steps over and one that is stopped ends inside what it met, as this game's missiles do; or the edge it leads with, once for each way it moves, where the move ended (`Terrain.MeetShotEdge`, answering with a `ShotEdgeMeeting`): it is stopped only when every tile across that edge stops it, its hit lands on every tile the edge reached, and it is tried once where it was launched before it first moves. By its middle or its edge nothing outside the room stops it, and a way out of the room does (`Room.HasExitOver`). Samus's missiles meet terrain by their middle and her beams by their edge; a beam fired down beside a wall flies past it. Or the side it leads with, as the cartridge's enemy shots do: tried where each move ended, stopped by any tile in it that stops a body (`Terrain.StopsEdge`), and resting against that tile on whole pixels; the pieces of Ceres's ceiling fall so, out of the ceiling they start in. A projectile whose own class moves it may ask for one such move that does not end it (`Projectile.MoveAgainstTerrain`), as this game's falling spark feels for the floor by a creeping move before it falls; and a class that moves it wholly says so (`MovesItself`), its speed then carrying it nowhere of itself, as the Ki-Hunter's acid moves down and then across. A class may also try a point besides the projectile's middle, after each move that was tried against the terrain where it ended (`Projectile.OnMovedToMeetTerrain`, `StrikeTerrainAt`), feel what stops it there as terrain is felt (`FeelTerrain`), and have the projectile burst there while it flies on (`BurstAgainstTerrainAt`): this game's `SuperMissile` does, which once it moves eleven whole pixels or more along an axis tries the point ten pixels on from where that move began, the cartridge's unseen link, so that a block its middle stepped over is struck all the same. |
| Meeting a target | Ends; passes through and can hit others; passes through and can hit the same one again once that one can be hit again. A target that takes no damage from it, or turns it back, stops it either way. |
| Met by the other side's shot | Destroyed; ignored. |
| Motion | Straight; accelerating; homing; does not travel (a bomb); with gravity. |
| Lifetime | Until it leaves the view by a margin, which its middle point is measured against, whatever its size; a set number of updates; until its animation ends: it is there through the last update of its timeline's last step, still moving and still harming what meets it, and goes as the update after begins. |
| Ending | Nothing; an `Effect`; another `Projectile` (an explosion with its own hit), which plays its first update in the turn that leaves it, being the projectile gone on to its end, where it holds the very place whose turn that is or holds none; given another of the room's places, the first free from the top, it plays in that place's turn, so from the next update for a place whose turn has passed. A projectile of a game's own goes on into another so too (`Projectile.GoOnInto`), as this game's Mother Brain's bomb goes on into the fire of its burst. Either is left at its middle, or at its front: half its size on along each way it was launched, as a beam's burst is. |
| Size | Its settings' own; a step of its timeline may give it another with the cue `size:<width>:<height>`, so a shot can swell or spread as it flies. The size a step gives on the projectile's first update is its own at once; one given later is its own once that update's move is made, so the move, and the terrain and the room's fittings met on it, go by the size it had, as the cartridge moves a shot and then plays its pictures. |
| Where it stands | In front of the player with whatever else is launched, or a `Standing` of its own against the player: Samus's beams and missiles stand just behind her, as the cartridge draws them. |
| Gaining speed | One gain along each axis; one launched diagonally may have its own. |
| Shaking the room | A `RoomShake` (strength, length, way, and reach: what of the room it throws, `ShakeReach`) started as terrain or a solid ends it, and one started the first time its hit lands. |
| Felt | A `Rumble` the player feels as it ends, with what its ending leaves (`ending_rumble`), as its explosion is felt: Samus's super missile heavy for as long as it shakes the room, her missile light for as long as its burst shows. |

A projectile needs its own class only for behaviour no setting gives it. One whose timelines drive it (its harm
turned on and off, stopped, shifted, scattered by `GameRandom.Scatter`, ended, each by a cue) and that moves its own way is a
`CuedProjectile`, the engine's: by itself a burst that plays out where it is, and the base of those that fly. A cue of its timeline may say that it stays through every touch of its target from then on ("stays"), shot down or not, as the bursts of this game's Torizos' orbs and the Golden Torizo's super missile do.

A weapon's projectile is of a class of its own where its data names the scene it is made from: the weapon's
"scene", or a shot's own "scene" in a variant (`WeaponShot.Scene`), which comes first, so that one equipment's shots
can be of a class the weapon's others are not. A projectile that meets terrain by its front edge and reads the
blocks that edge reaches some way other than the room's scan of the edge overrides `StrikeWithEdge`, through which
its hit lands on the tiles reached and on what stands on them: this game's `WaveShot`, the Wave Beam's and the Hyper
Beam's shots, reads the blocks its edge spans as it moves up or down in the room's reading order, as the cartridge's
Wave scan does, so that by a side edge of the room it strikes blocks, and a door's cap, along the far side.

A projectile's update has two parts, its move and its timeline's step, in the order the cartridge runs them, which runs the enemies' projectiles and the player's apart. One of the enemies' moves and then plays its step: the cues of a step come once it has moved, so a cue that sets it going takes effect with its next move, and a timeline its move turns it to, as a sonic boom's burst at the wall it meets, begins on that same update. One of the player's plays its step and then moves; a timeline its move turns it to begins on that same update too, its first step played once it has moved, as the cartridge animates the player's shots after their moves.

### Pickup (base), Effect (base) and Remains

- A `Pickup` is a temporary drop of a `PickupType`. It owns its position, what it gives and how long it lasts; it
  gives itself to the player on contact and expires. It records nothing in `Progress`.
- An `Effect` is a short-lived visual. It owns its position and animation. It does not collide, deal damage, change
  gameplay state or use `GameRandom`. Its timeline's cues may ask for sounds, and may change how it drifts.
  Being left is the first update of its first picture, and it shows the step each update belongs to
  (`TimelinePlayer.Shown`), so a later picture and the cues that come with it come together; one that does not
  loop is gone on the update after its last. The room gives the effects their turns as the enemies' pass ends, and
  not while the enemies are held still; one left later in an update first takes a turn on the next. An effect that
  holds a place takes its turn in the order of the places, with the enemies' shots, the remains and the pickups
  that hold the others, and stands still when they do: the cartridge steps it as one of them.
- An enemy dies in the death its data gives for what destroyed it (`Enemy.Die()`), or in one it names itself as it
  dies (`Enemy.Die(death)`), as this game's Powamp names its by the place its burst's last spike took among the
  room's places. An end that does not strike it dies it in the death its data gives when no hit decides it
  (`Enemy.DieUnstruck`), whatever hit last emptied its health: Mother Brain's end of her first form ends her Rinkas
  so, each on its next turn of its own, in the small death the cartridge gives them, with its drop.
- `Remains` are what a destroyed enemy leaves where it died, when its data names a death to play: the timeline of
  that death, which may differ by the kind of hit that destroyed it. The enemy itself is gone at once. The remains
  play the death, asking for the sounds its cues name and scattering the effects they name, placed by `GameRandom`;
  on the death's "drop" cue, or as it ends, they roll the enemy's `DropTable` and leave the pickup; and they hand
  the enemy that takes its place, if one does, to the room, which adds it once the pickup is gone. So a drop appears after the explosion,
  not under it. An enemy with no death to play leaves its drop at once.

**A projectile may become a shot of another type** where it is and going as it goes (`Projectile.BecomeShotOf`):
its hit's damage and kinds, its size and its timeline or picture become that type's, and a size its old timeline
had still to give it on that update is not taken. The spazer attack's leading lights become the trailing pair's
shot so as they start to fall, at the echo's first size and its animation begun on that update.

**A projectile that stops shots** (`"met_by_shot": "stops"`) takes nothing from a shot of the other side that meets
it: the shot is spent on it as on anything it is stopped by, and it stays as it was, as the cartridge's indestructible
dud does: this game's `DudShot`, which sounds the dud, lets a plasma shot go on through, meets only beams and missiles,
and says through `Meets` on which updates it meets anything, as Botwoon's segments (`BotwoonSegment`, meeting nothing
in his wall) and a Nuclear Waffle's burning links (`NuclearWaffleLink`) are.

**A projectile shot down** stays what it is and where it is: it holds still, stops shots no longer, and harms
what it touches whatever its data said of it and ends on it. The rest of the player's shots that stand in its
square on the update it is shot down are spent on it all the same (`Projectile.MeetShots`: whether it stops shots is
asked once, as its turn in the room's pass begins). A shot of the player's spent on one of the enemies' shots in
that pass is only marked: it shoots down every other of their shots that stands in its square on that update too. One whose data gives it no end to play (`"shot_timeline"`) is
gone on its next update, leaving what it drops then: until then it is still shown and still holds its place. One
with an end plays it, from the start again for each shot that strikes it; and on the update after the end's last
picture has shown its time through what it drops
is rolled and left as a thing of its own: it takes a free place of the room while the projectile still holds its own, and where none is free nothing is rolled and nothing left, as the cartridge makes such a drop a new projectile before it deletes the old. A roll of nothing takes that place too, for the pause of a spent drop. Phantoon's flames, the Torizos' orbs, the Golden Torizo's eggs and the
super missiles it throws back, Crocomire's fire, the rocks Kraid spits, Draygon's goop and what an eye door spits end so, and so does the bug a Kago lets out (`KagoBug`, one of the hive's shots with a class of its own: it moves itself against the blocks, and its timelines' cues read the random number as its last turn left it, since the cartridge's bug plays its pictures once it has moved). A Magdollite's lava has no end to play: the cartridge's shows nothing of its own and leaves its drop on its next update.

**Places for the room's objects** (#4108). A room may keep a count of places its objects share (`GameDefinition.RoomObjectPlaces`, 40 for this game, as the cartridge's PLMs; `RoomObjectPlaces`, made as the room is set up): what raises a room object takes one, and none is raised when all are held. A place is freed only on the room's objects' own turn: what lives one turn (`TakeForOneTurn`) is gone at the next, and what a holder keeps (`TakeFor`) it gives back as it is done, so that while the room's objects are held still, as under this game's G-Mode, the places fill. A block's reaction takes one, as the block is struck, stood on or met by the player's body (`Terrain.Meet`), and gives it back as its reaction ends; with none free the block does not react. A block a room object holds up (`BlockType.HeldByRoomObject`, "held_by_room_object": this game's crumble, Speed Booster and bomb blocks, the cartridge's special and bombable blocks) stands only while it holds a place or one is free: with every place held and none its own, it is as air, as players see in G-Mode ("only if they haven't been stepped on before"). A block that acts by a room object on whoever is in it (`BlockType.ActsByRoomObject`, "acts_by_room_object": this game's sand) takes a place for one turn at each of the three points of the player it is found at, every update, and does nothing at a point where none is free; with every place held and none taken for it, nothing of it acts on them, its pull, its hold, its stop of their speed up and down or its limit on a press, as players see the sand do nothing in G-Mode. A barrier (a door's cap, a gate, a gate's switch) takes a place for one turn for each hit that comes to it, sealed or not, and with none free the hit is lost and the barrier untouched; while the room's objects are held still, what a hit does to it waits for its first turn after, so that no door or gate opens in G-Mode, and one struck with a place free opens as it ends. A barrier takes only the last hit that came to it, a refused one included: what a hit does waits until the room has its barriers take their last hits (`Barrier.TakeLastHit`) once the player's shots have all moved, and a hit that came later is taken as the barrier's own turn begins, as the cartridge's door acts only on the last hit told it. So a Chainsaw shot, which strikes a Power Bomb's blast's border with its own hit after the blast does (`PowerBomb.StrikeBorder(Room, Hit)`), keeps a yellow door the blast passes shut (#4374). A barrier whose data says it is shown on its first turn (`Barrier.ShownOnFirstTurn`, "shown_on_first_turn": the gate) stands aside, unseen, passable and struck by nothing, from its room's setup until its first turn, as the cartridge's gate draws its column on its own first update; entered while the room's objects are held still, as in indirect G-Mode, it stays so until they are let go, and the gate takes no place for its column if the player holds still what enemies launch as the room is set up (#4193). An item's touch takes a place for one turn on each update she touches it, and is lost with none free, so that an item passed through with every place held is never hers. What strikes the room's blocks in a square, a bomb's cross or a Power Bomb's border, strikes the items lying uncovered there too (`Item.StrikeIn`): one whose type is struck by a kind the hit carries (`ItemType.StruckBy`, "struck_by", which the extractor writes as the bomb and the Power Bomb for every item) takes a place for one turn and nothing more. A reacting block gives its place back on the update after its reaction ends, as the cartridge's room object leaves on the update after it set its block back. A layout may name what a read halfway through a tile finds (`TerrainLayout.Halfway`, "halfway": column, row and block type), which the extractor writes from the cartridge's straddled terrain for the tiles a Wave shot's horizontal scan reads halfway through once it runs past the room's ceiling, where a beam breaks what it finds; `Terrain.TakeHitHalfway` sets off a reaction of its own for every such hit, a block made for it that holds a place through its breaking and regrowing, the tile where the read starts showing its pictures while it lives, the latest's where several do, as the cartridge's block there does (#4388), and nothing else of the tile changing. The game's `WaveShot`, moving across with its leading strip above the ceiling and its middle not, reads as the cartridge's scan does, and in a room 128 blocks wide its scan lands halfway through the top rows' blocks in the room's right half: the Speedless Speedway (#4123). A trigger that acts by a room object (`Trigger.ActsByRoomObject`: this game's scroll triggers, written so by the room generator's `camera.py`) takes a place for one turn on each update it fires, the triggers of one region one place between them, as one room object of the cartridge tells every screen its region changes; with none free it tells nothing, and while the room's objects are held still what it tells waits until they are let go, so that the view does not follow her in G-Mode.

**Places for what enemies launch and leave.** A room may keep a count of places (`GameDefinition.EnemyPlaces`;
none, unless the game says) for the enemies' shots, the remains of the destroyed and the pickups dropped. Each
holds one place while it is in play; every projectile of the enemies' holds one, and an effect holds one where whoever leaves it says so (`Effect.Of`, as the dust and
sparkles the cartridge counts among its enemies' projectiles do), playing with the room's other effects all the same. An effect may be left as one that must lie in a square of the view to go on (`Effect.StaysWithin`): the first update of its own that finds it outside, it is gone and its place free, as the cartridge's dust and explosions are gone outside the view its enemies count; this game leaves every effect that is of that kind on the cartridge so, the old code's dust and explosions (`EnemyProjectileEngine.SpawnDustOrExplosion` and Ridley's own `SpawnRidleyDust`) each checked against its own maker, and leaves the dust and sparkles of other kinds as they are. The effect a projectile leaves on ending holds one where its settings say so ("ending_effect_holds_place"), and stays within such a square where they say that too ("ending_effect_stays_within"); the projectile is then out of play first, so the place it held is free for it. A thing takes the highest free place, and with none free it is not made (`Room.Spawn`
says so): a shot is not fired, a death leaves no remains, and a drop made outright is neither made nor rolled.
They take their turns from the highest place down, each place asked as its turn comes, so what takes a lower
place during the turns has its turn among them and what takes a higher one waits an update; the enemies' shots
are tried against the player, and the player's shots against them, in the same order. A place is free the moment
what held it is taken out of play. Where the places are counted, each keeps what its last holder left there
(`PlaceLeftover`): where it was, in whole pixels, and the speed it had. A projectile leaves its own; an effect
leaves where it is with the speed it found, unless its leaver gave it a speed to leave (`Effect.SpeedLeftInPlace`,
as Mother Brain's blasts that follow her or Samus leave how far from them they lie); anything else that holds a place says what it
leaves by `ILeavesInPlace`, or leaves where it is with the speed it found. What takes a place is told what it finds
(`Room.FoundInPlace`), and a thing that sets no speed of its own as it is made starts from it, as this game's Kago
bug does. The session carries the leftovers from the room left to the room entered (`GameSession.PlaceLeftovers`),
and a game begun again has none. An effect left in a free place plays its first update on its first turn among them, not as it is left (`Effect.EnterRoom`): on the update it is left if its place's turn is still to come, and on the next if the turns have passed it, as the cartridge counts its projectiles. One left in the place of what leaves it (`Room.SpawnInPlaceOf`, asked of with `Room.TakesOverPlace`) goes on from that thing and plays its first update as it is left; so does one given the place whose turn is being taken, what held it having just left it in that turn (`Places.HoldsTurnUnderWay`), as the cartridge's pass hands the rest of a place's turn to whatever holds the place then: this game's Mother Brain's bomb's explosion, left in the place the bomb gave up as it burst, lasts as long as the cartridge's. This game's Rinka puff left in the enemies' turns, and its glass shard's sparkle in a place the turns have passed, last as long as the cartridge's. The pickup remains leave takes the place they held (`Room.SpawnInPlaceOf`)
and waits an update for its first turn; the game may say that remains in some place leave no drop though they
roll for it (`GameDefinition.RemainsLeaveDrop`). Every roll of a drop table is `Pickup.Roll`, which leaves what was
rolled as the game leaves it (`GameDefinition.DropLeft`: that drop, another, or none, which leaves what a roll of
nothing leaves; this game's hard mode leaves no energy and halves a Missile drop). A spent drop goes on holding its place: when a pickup is taken or
runs out, when remains leave nothing, and when a drop made outright rolls nothing, something that shows nothing
holds the place for `GameDefinition.SpentDropUpdates` more updates (`Room.HoldPlaceOf`, `Effect.HoldingPlace`). A part of an enemy that the cartridge makes one of the enemy's shots, and that meets the player's shots and touches the player as those do, is a shot of the enemy's own of a class of its own (a `Projectile`), which the enemy places itself and which says itself when it meets either: Botwoon's thirteen segments (`BotwoonSegment`), each taking its place as he is set up, one the room has no place for not being there, met in the room's pass of the player's shots against the enemies' (squares of `GameDefinition.ShotMeetingSquare`) while out of his wall, and handing its place to its explosion as it lands; and a Nuclear Waffle's four burning links (`NuclearWaffleLink`), each fired as it enters the room, one the room has no place for not being there. A part of an enemy or a fitting of the room that the game counts among those places holds one the same way, by something that shows nothing until its owner takes it out (`Effect.HoldingPlace(at)`), and goes without where none is free; one that the cartridge steps as one of its enemies' shots may act on its place's turn, after the enemies have had theirs (`Effect.HoldingPlace(at, onTurn)`), as this game's Mother Brain's turrets go once she has asked, so that her Rinkas, ending on the same update, find their places still held: this game's Yapping Maw holds four for the links of its neck, as it is set up; Spore Spawn one for each link of its stalk, for good, and one for each place in the ceiling its spores come from, until it dies; the Tourian statue's hall one for each of its base and its two guardians that stand in the room, as it is set up, and one for each puff of its sinking dust while the dust is raised, its lights, sparks, tails, splashes and spirits being effects that hold their own; each turret of Mother Brain's room one from as it is set up until it is put out, one the room has no place for not being there; and each bug a Kago lets out, a shot of its own (`KagoBug`), holds one for as long as it lives, and is not let out without one; the downward gate (`Gate`) one while its column stands, and the save station one for its electricity while it saves (`Station.WorkingEffectHoldsPlace`). The eye door's eye leaves its smoke and the puffs of its destruction as effects that hold their own, and draws its number for one only when it was made. And
what takes a destroyed enemy's place arrives as that pause ends. This game keeps eighteen places, and its remains in the first
leave none, as the cartridge's death explosion in its first place never becomes a pickup.

**A shot meets what is solid and hittable.** A projectile that reaches a solid that stands as part of the room, such
as a door's cap, delivers its hit to what is there before the solid stops it. Terrain stops it first. A shot of a
class of its own that moves itself and meets terrain its own way (`Projectile.MoveAcrossMeetingTerrain`,
`MoveDownMeetingTerrain`) is stopped by such a solid as by the room's blocks. A shot reaches
such a thing by what of it meets terrain: its body, or its middle point alone for one tried by its middle, so that
a missile flying a pixel clear of a cap's column passes it though its body overlaps; and so it reaches an enemy
that takes its turn with the room's objects (`Enemy.ActsWithObjects`), as this game's eye of an eye door is the
two blocks it lies in. One that meets
terrain where each move ends by the edge it leads with meets such things the same way and at the same moment, as
the blocks they are on the cartridge (one tried by its middle meets them too only where each move ends, by the whole square its middle lies in): the square of the room one lies in stops the edge as a way out does, the shot's hit lands on whatever of them lies in the squares reached (once on each), and what the
thing answers does not end the shot; as it moves it neither hits nor is stopped by them. An enemy may stand so
too, as this game's wall cannons of Draygon's do: then no shot is tried against it in its own turn
(`Projectile.MeetEnemy`), only as the blocks it is. A shot whose settings say
it meets nothing of the room (`ProjectileSettings.MeetsRoomThings`, "meets_room_things") reaches none of these, the
thing that stands as part of the room or the enemy that takes its turn with the room's objects: it is a shot the
cartridge never tries against its blocks, as this game's echoes of a shinespark are, which open no door. A solid that
does not stand as part of the room, an enemy's or a thing's that was an enemy on the cartridge, is solid to the
player alone and no wall to a shot: it stops one only by what it answers when the shot's hit lands on its hurtbox.

**Where an enemy's shot starts.** An enemy's shot starts on the whole pixels of the place it is fired from
(`Enemy.Fire`), as the cartridge starts nearly everything its enemies launch. One fired with `keepsPartPixel` starts
exactly there, part of a pixel and all: a Cacatac's spike starts with the part of a pixel its shuffle left it.

**What a shot sounds as.** A projectile's settings give the sound asked for as it ends, however it ends
(`ending_sound`, as a bomb's blast has), and the one asked for only where terrain or a thing of the room meets it
(`terrain_sound`), as they give the room's shake for terrain and for a target: the cartridge sounds a beam's or a
missile's impact against its blocks, and not as its hit lands on an enemy.

**A shot's harm is its own, unless its launcher settles it.** A `ShotType` launches its projectile with the damage
its data gives (`Launch`). Fire that does the harm of what it came of is launched with that harm in its place
(`LaunchDoing`): a flame of Ridley's does what the fireball it came of does, which differs between its two fights.

**Pictures for a room's graphics.** A layout names the set of graphics it is drawn with. A picture's path may hold
`{graphics}`; a room loads such a picture from the folder named for its own set, so that something the old game
drew with the room's blocks looks as that room's graphics draw it.

**Where a timeline's pictures lie.** A timeline's data may give an offset: where the top-left corner of each of its
pictures lies from the place of the thing shown. It is added to whatever offset the thing has of its own, so
pictures cut to one shared size need no thing to know that size. A step may give an offset of its own, added to
the timeline's for that step: a picture that moves about as the timeline plays. A pickup shown by a timeline is
drawn where the timeline's offset puts it; one shown by a lone picture has it centred.

### Components (`engine/actors/components/`, `engine/collision/`)

| Component | Job |
| --- | --- |
| `Collider` | A rectangle with a role: body, hurtbox, hitbox or solid. Holds no behaviour. |
| `Mover` | Moving a body through terrain and solids, one axis at a time, carrying what stands on a moving solid, and reporting what stopped it. |
| `Health` | Current and maximum health, and reporting when it runs out. |
| `Enemy`'s turn while hurt | A hurt holds an enemy's behaviour off while it flashes, where its data says it is stunned so; its timeline goes on, with its cues, as the cartridge's animation does through a hurt, and stops only while the enemy is frozen. What else of it goes on meanwhile it does in `WhileHurt`, called in the behaviour's place on those turns: parts of it that are things of their own on the cartridge, or what its hurt itself does (Draygon takes the current of Samus's grapple there). An enemy may make itself hurt with no hit (`BeHurtFor`), and may end its hurt and its flash at once (`EndHurt`), as one whose death begins on the hit that killed it does. A hurt that has no flash ends with the turn it began on. The flash is shown as the turn ends, while it still runs once the turn has counted it down, on the updates the game's definition gives it (`EnemyFlashUpdatesEachWay`: for this game two updates of every four, by the enemies' passes counted with the one drawn, which every enemy shares, so that enemies hurt at once flash together), and a frozen enemy's look shows steadily until few updates of the freeze are left and then blinks (`FrozenLookSteadyUpdates`, `FrozenLookBlinkUpdatesEachWay`); on an update a frozen enemy's flash shows, the flash is what it shows, over its own look, so that a frozen enemy that is hurt shows its flash and its frozen look by turns; an enemy that shows its hurt its own way says so (`ShowsHurtFlash`, as Kraid does). An enemy's own count of its turns (`Updates`) reads, while a turn is played, the turns it had before that one, so its first turn reads none: the count moves on once the turn's behaviour has been played, a hurt's or a frozen turn too, and before its timeline moves on. What an enemy times by its own count (a cadence, a choice a number drawn is added to) reads it so. |
| `StateMachine`, `State` (base) | One current state; each state holds its own data and names what it changes to. An owner with a say in what it enters is asked what it makes of each state before the current one is left: it gives the state asked for, another in its place, or the current one when it stays as it is. A state may cover the current one, which is kept beneath it as it was, neither left nor stepped, until it is uncovered (`Cover`, `Uncover`); what it covers can be asked (`Covered`, and the player's `Player.Covered`), as this game's scope asks what a refill from the reserves covers, the refill leaving her pose as it was. |
| `TimelinePlayer` | Stepping a `FrameTimeline` once per update when its owner says, and reporting the step and any cue reached. The owner acts on the cue. It gives two steps: the one it is on (`Current`), which the next update falls in and which is already the following step as a step's last update is played; and the one the update last played belongs to (`Shown`), which is what is shown, so that a step's picture comes on the update its cues do. An owner whose start itself counts as the first update of its first step plays one update as it starts. Another timeline may be made to follow the step it is on (`FollowWith`): the step keeps its updates, and the other begins from its first step where this one's next would have. |
| `Enemy`'s shake | An enemy may be shown shaken for a number of updates (`Enemy.ShakeFor`): a pixel to the right or left by turns, two of its turns each way by its own count. Only what is seen moves. This game shakes an enemy Samus launches a wall jump from. |
| `Enemy`'s hold from outside | An enemy may be held off what it does of its own for a number of its turns (`Enemy.HoldOff`): it takes the turns, its hits are settled and its count moves on, but it does not behave, and its timeline stands through as many of the first of them as are asked. Its own size (`OwnRect`) is the box it moves through the room by, failing one its solid box, failing that a box that can be hit. This game's grapple line holds the enemy that gives it up, or shocks Samus through it, for two turns, the timeline standing through the first. |
| `ActorVisual` | Showing the frame gameplay selects, hurt flashes, glows, colour changes and dissolves. It can show its picture row by row, each row naming the row of the picture drawn there. Never advances gameplay. A visual `LitAsOneBody` is lit all over as one body even where its picture is drawn in front of Samus (Kraid's head, foot and arm, #4201; Botwoon's head, drawn in front of the room's things once out of its hole, #4599): drawn in front it took light only at its outline, none of her visor's, and flashed flat grey against his shaded body. One whose `OutlineCatchesLight` has the lights falling on it catch its outline at whatever depth it is drawn, as they catch a wall's face; behind the front her visor's light is among them: Ridley, unseen in the dark with his colours see-through, shows his outline in her visor's light and no glow of his own until he has come out (#4550); his colours unseen, the light his outline catches is the light's own colour (`EdgeLight.OwnColours`): tinted by his dark purple it showed a few specks. One `FrontUnderCaps` draws its front part just under the doors' caps (`RoomDepth.TilesInFront` less one), so a Draygon cannon's electricity stays behind the cap it sits in (#4229). | In the lighting experiment (#3999) the room's lights fall on its picture unless the thing gives off its own light (`GivesOwnLight`, kept by `SurfaceEmission`); drawn in front of the room's things (in front of the player), nearer than every light in the room, it is lit about its outline only (`EdgeLight`).
| `RowCrumble` | Working out which rows of a picture show where as it crumbles away from the bottom up, after an optional wait. An `ActorVisual` shows them. |
| `ColliderPoses` | Where a thing's collider nodes are in each of its named poses, from its data. Taking a pose moves the colliders it names and switches off the others any pose names. A timeline's cue takes the pose that goes with the picture it shows; the owner decides what else a pose means. |
| `PatchSequence` | A change to the room's terrain that takes some updates: each of its named patches in turn, played by the room (section 5, "Terrain that changes over some updates"). |

**Why, and extending it.** The base classes are the engine's answer to "what is one of these?", written so the
fork gets a working player, enemy and projectile by supplying only what is its own. So the pressure is always
downward: when Samus or an enemy needs something, first ask whether any game's player or enemy would, and if so
build it in the base as a property, a state or a system, switched on by the game. Wall jump, crawl and jumping
while crawling were all placed that way. Game-layer states are the exception, kept for things with no general
version. The tables here (standard states, projectile settings, movement components, body powers) are starting
sets drawn from this game, not limits. A new row is right when a second thing needs the same behaviour or when the
behaviour is plainly general; a new setting is right when two things differ in a way the existing settings cannot
say. What must never happen is the old shape: one actor made of several entities, state held in flags beside the
state machine, or one actor reaching into another.

## 7. Collision (`engine/collision/`)

| Type | Job | Does not |
| --- | --- | --- |
| `CollisionWorld` | One per room. Knows every registered `Collider` and the `Terrain`; answers overlap questions in a stable order. | Decide what an overlap means. |
| `Collider`, `Mover` | See components. | |

**A sloped tile cut in steps** (`SlopeShape.Step`, a layout's "step" on the tile; this game's half and quarter
blocks are cut in steps of eight) stops a move tried only where it ends at the start of the step it would have
ended in, whatever lies in the step before, so a move long enough to end in the far half of such a tile rests
there, as on the cartridge; and a move down that it stops leaves the body held as sloped ground holds it, so its
owner presses down to it by a pixel. A shape with no step is met pixel by pixel.

**How much of its way a move tries** is an option on the call (`MoveOptions.Tries`, a `WayTried`). The plain move
tries every pixel of the way: it stops flush against the first thing it comes to, at the start of the pixel it stops
in, and never carries part of a pixel into what stopped it. A move tried only where it ends (`WhereItEnds`) is the
other way. Such a move says what it reached (`MoveResult.Reached`): the stretch of the body's leading edge, where
the move was tried, that came before whatever stopped it, in the order the edge is asked about (from the top for a
move across, from the left for a move down unless it is tried from the right). Every move of the player's body goes
through the player (`MoveBodyAcross`, `MoveBodyDown`, `TryBodyAcross`, `TryBodyDown`), which keeps what the update's
moves reached, made or only tried, so that what is taken by a touch can ask (`Player.Reaches`): an `Item` asks it,
and the room asks it of each of its exits. The count starts afresh on every update, one the player is held through
included (`Player.BeginUnplayedUpdate`), as a room's tube ride holds Samus and moves her itself. The rest of the way:

- Solids are tried first. The first registered that the body would overlap where the move is tried, and does not
  overlap already, stops it: the body goes the whole pixels between them and keeps its part of a pixel, losing its
  part of a pixel up and down when it lies exactly against the solid. The move is tried one pixel beyond the one it
  reaches, unless it ends exactly on a pixel. Terrain is then not tried. A move up or down asks after solids even
  when it goes nowhere, downward unless its mover says upward (`stillUp`: the last try of a taller form's fitting,
  made away from the solid that stopped the first, whatever is left of the growth). A move across that goes nowhere asks after them the way its mover says it is tried
  (`stillToward`), and not at all when it says none: the player's own moves say the way their speed would carry
  them, as the cartridge feels for a solid enemy ahead of Samus on every move of hers across, so one standing
  against something solid, part of a pixel into their own, is stopped by it and loses their part of a pixel down.
  A mover may also say the solids are felt for another way than the move's own, by its size (`feltToward`): the
  player's own moves feel for them the way their own speed goes, as the cartridge does, so a block carrying them
  back is stopped by something solid just ahead of them.
- Otherwise only the terrain the body's leading edge would end in stops the move (`ITerrainShape.StopsEdge`): what
  lies on the way, short of the end, is passed, and a move that ends beside something, part of a pixel short of it,
  is not stopped. The tiles the edge would lie in are tried in turn from its top or left end, or for a move up or
  down from its right end where the call says so (`MoveOptions.TriesFromRight`: this game says so on the clock's
  odd updates, as the cartridge's scans alternate), and the first that stops the move decides and is reported
  (`MoveResult.StoppedByTile`), so a player stopped by one tile of the ground stands on that tile alone. Stopped,
  the body rests against that tile, never further back than where it began: at the far end of its pixel when it
  was going right or down, at the pixel's start going left or up. A move so stopped went whole pixels.
- A solid that stands as part of the room, as a wall does (`Collider.StandsAsTerrain`), is met as terrain is and
  not as a thing in the way: by the leading edge alone, the body resting against it at the end of its pixel. This
  game's door caps, gates, gate switches, item shells, stations and Draygon's wall cannons stand so, having been
  blocks of the cartridge's rooms; what was an enemy there, frozen or solid, does not. Where such a thing's own
  blocks change in play, as a broken one of Draygon's cannons becomes the spikes it is on the cartridge, the
  change is a patch of the room's terrain (`Terrain.ApplyPatch`), which the player meets as any terrain.
- Sloped ground that holds things up by their middle stops no move across. A move across may be tried as going
  further than it goes (`triedAs`), as one the ground lets only a share of through is. Once it has moved, or tried
  to, the body is put where such a slope's surface is under its middle, however far (`MoveResult.PutOnSlope`): up
  out of a floor its feet have sunk into, then down from a ceiling its head is in or against. Down, such a floor
  stops only the body's middle column, and stops a move that would end resting exactly on it as well; the body then
  goes the whole pixels of its move, less what the slope takes back, and keeps its part of a pixel. Up, such a
  ceiling stops the middle column and the body does not move at all. A floor of the kind stops no rise and a
  ceiling no fall. A move may say instead that it rests against such slopes (`MoveOptions.RestsAgainstSlopes`), as
  the cartridge's enemies do and this game's enemies' moves say: stopped by one, down or up, the body is left on
  the slope's surface, wherever that lies from where it began, at the end of its pixel that lies against the
  slope, as against any other terrain.

The game says which way its player's body is moved (`GameDefinition.BodyMoves`). The player's own code then reads only what a move reports: a player moved the second way has landed
when ground stopped a fall, not when they come to lie on it, stands on the terrain that stopped a move down of
their own, and, once a slope has taken hold of them, is pressed to the ground one pixel only until they next move
up or down.

**Why, and extending it.** Collision finds; owners decide. That is why there is one mover and one overlap query for
everything, with differences as options on the call. A new need (a new way of treating slopes, a new edge rule) is
a new option whose default is the plain behaviour. If the option exists only for one of Super Metroid's oddities,
the non-default choice is supplied from `game/compatibility/`. The architecture guide has the rest.

## 8. Presentation, audio, input and content

| Type | Lives in | Job | Does not |
| --- | --- | --- | --- |
| `MessageBox` | `engine/ui/` | Showing a message, across the screen with its middle on the style's line, as much of it as the window about that line shows: what it shows is the message written out (`MessageLettering.Lay`) or its picture, drawn for the room's set of graphics (`GameDefinition.MessageBoxFile`); a question has a picture of each answer chosen. | Grant the item it announces, perform the save it asks about, or decide what is shown or when it goes (`MessageBoxMode`). |
| `MessageLettering` | `engine/ui/` | What a written message is drawn with, read from the message style's `written` group (two `PixelFont`s, a cell of the box, its width and edge, a glyph per control, an icon per message), and its layout: the title centred, each paragraph after an empty line, broken between words to the box's width and centred, a picture among the words on the line's foot; the box as tall as its words. | Choose the words (the game's `WritesMessage`). |
| `WrittenMessage` | `engine/ui/` | A message the game writes: a title and paragraphs of pieces (`WrittenPiece`): words, pictures, and things the game draws itself at their own size, as it draws them elsewhere. | Lay itself out. |
| `MapView` | `engine/ui/` | Drawing an `Area`'s map from what `Progress` says is explored and revealed. It may be told to show more than that (`Reveals`: what the area's own map would chart, or every cell), as this game's tester's assists ask of the minimap and the pause's map. The minimap, the pause map and the file-select map are all this, at different sizes. An unexplored cell and the cell the player is in (`Here`) are drawn from the area's own sheets for them where it has them. The labels lie over the cells and the markers over the labels, as the cartridge draws them by kind; a marker that changes shows the picture its facts give it (`PictureOf`). A view may draw any of the three alone, as where the cells show through an opening and what lies over them does not, or where something of the game's lies between the labels and the markers: this game's map of a saved game lays the save's marker there. | Decide what is explored.  |
| `LitColours` | `engine/ui/` | The colours of some pictures that stay lit while everything else is dark: a list of colours, by region where a colour is lit in one region of a picture and not another, and the way of drawing that shows those colours alone of whatever is drawn with it. What stays lit under a cover of the screen is drawn again over the cover with it: a room's tiles through a door's passage (`LitTiles`, in `engine/world/`, which draws a terrain's tiles a second time wherever it is put; the room left gives its terrain up for it, `Room.ReleaseTerrain`). | Fade anything, or know why a colour is lit. |
| `ColourSteps` | `engine/ui/` | Steps of colours played over time on whatever they are shown on: each step shows some colours of the pictures as others for a number of updates, with a step to go back to after the last, and a sound a step may name, handed to its owner as the step begins. Its first update shows its first step. A room's `ColourEffect` plays one on the room's pictures; a screen that is no room makes its own and gives it its turn each update, as the flight to Ceres does for the gunship engine's flicker and the station's navigation lights. | Know what it is shown on beyond being told, or ask for a sound itself. |
| `ScreenLayer` | `engine/ui/` | A layer of the screen whose things are laid out on the standard screen, wherever the display places that: it follows the display's own placing of the standard screen in its middle, as what is drawn beneath every layer does (the host sets the root viewport's canvas transform to it). Every screen of the game, the HUD and the message box are drawn on one. `WholeDisplayAround` gives the whole display in the coordinates a thing is placed in. | Cover the display past the standard screen by itself: a `ScreenCover` on it does. |
| `ScreenCover` | `engine/ui/` | A colour over the whole display however wide or tall it is, or over some rows of it all the way across (`RowsOnly`): the backdrop of a screen laid out on the standard screen, and the HUD's black strip across a wide display. It keeps to the display as the window changes. | Anything but colour. |
| `ScreenFrame` | `engine/ui/` | Black over the whole display but the standard screen, on a layer over the layers of the screen it frames (`FrameLayer`) and under the screen's darkness. This game's opening frames its two flashbacks so while each is up, and nothing else of it. | Know what it frames. |
| `ScreenFade` | `engine/ui/` | Fading, flashing or whiting out the whole screen over a set number of updates, smoothly or in a set number of even steps, and reporting when it is done; or showing the screen covered so many parts of so many, for whoever paces a fade of its own. | Know why it was asked. |
| `ScreenDarkness` | `engine/ui/` | How dark the whole screen is beneath whatever shows play, in the game's number of levels, with the pace of the fade stepping it. The session keeps one (`GameSession.Darkness`), so it outlasts whichever mode set it: a mode that darkens or brightens the screen steps it and leaves it where it stands, and whoever fades it next goes on from there (a pause's darkening cut short by a refill, a door or the time up leaves the screen that dark; the time up goes black from there; a door forces it fully lit; a game started afresh starts lit). A fade the cartridge runs from a level of its own shows that level on each of its updates and leaves it so (the departures from Ceres and from Zebes, from fully lit to black, and the arrival); a pause the player asks for sets its own pace, and one a station asks for goes at the pace the last fade left. It is drawn over everything, only while play is on screen or kept beneath the mode in control. | Fade anything but the screen beneath play: a mode that has let play go shows its own screen with a `ScreenFade`. |
| `WorldLight` | `engine/world/` | How lit the world is while play is on screen (the experiment of #3999): the main canvas's one modulate, kept by the session (`GameSession.Light`) and drawn while play is on screen or kept beneath the mode in control, as `ScreenDarkness` is. The world is always somewhat dark (`WorldDark`), and a room may darken it further (`RoomDark`, which a room sets back to none as it is set up; the Fireflea rooms' dark goes through it). What gives off its own light is modulated by `Shining`, the dark undone, so it shows as bright as it is (the 3D shots and flare). Lights bring things back: Samus's visor (`VisorLight`, which shows in the room's air (`AirLight`) as a lamp's beam does, where nothing stands for it to light, the cone shown there reaching a fifth less far than her beam lights what it falls on, a light of its own (#4467); a long, wide cone the way she looks, which is the way she aims, ahead, up, down or slanting, nothing out behind her, and a glint on the glass; facing the screen, a soft glow about the glass instead, casting shadows as the cones do; facing the screen is told by her look (`SamusLooks.FacesOut`: an elevator, a save station, the gunship) or her form; the glint alone while she spins or her X-ray scope is open, or with VISOR LIGHT at 0; none in the morph ball, in a crystal flash, aboard the gunship or in the Toilet), a door cap's surface (`SurfaceEmission`). Every picture carries a normal map worked out from its own shape and shading (`ContentLibrary.LoadTexture`), and the terrain's surface tiles cast shadows (`TerrainShadows`). Layers over play (the HUD, menus) are not darkened. The lighting and the effects in depth can each be switched off (`Look`, `Shows`, `Switch`): with the lighting off nothing is darkened but by the room's own dark, every light in the game is hidden and every occluder (both as each comes into the game, by the scene tree's `NodeAdded`, and all at once as the look is switched); every effect reads its look's switch where it decides whether to show. A scene shown as the cartridge showed it holds every look off whatever its switch (`ShowsCartridgeOnly`), keeping the switches for when it lets go: the opening's flashbacks (#4545). How dark the world is goes from none, the cartridge's, to the lighting's full darkness (`Darkness`, a share of the usual darkness, as the player sets it: up to the usual, that share of the dark; past it, the usual dark laid again as many times as the share is, twice at the most, `MostDarkness`, #4565). The darkness works as a contrast: every light and every glow is given at the share of its strength the darkness is set to, up to the usual (`Given`; a glow laid over the world is modulated by `Glowing`, the dark undone at that share), so at no darkness nothing in a room shines brighter than the room about it (#4673); each source sets its own light's energy or its glow's strength from it, and the looks a light falls on (the rock, its edges and the room's air: `TerrainLight`, `EdgeLight`, `AirLight`), which take a light's colour alone, read it as the global shader uniform `light_given` (project.godot's shader globals), which it sets. The room's own dark is the cartridge's and is taken whatever the lighting is set to, switched off or at no darkness: the Fireflea rooms darken as they die either way (#4513). A room version may be lit (`RoomVersion.Lit`, `RoomLit`): only a slight dark lies over it (`LitRoomDark`), in place of the world's and the room's, so what gives off light still stands out a little, and Samus's visor gives off no light in it: inside the Wrecked Ship once its power is back (#4274, #4329). It keeps, for the room's air, which draws its lights itself (`AirLight`, #4737): every light in the game, in the order each came into it (`Lights`, with `LightLeft` as one leaves), and the outlines of everything that casts shadows (`Casting`), each told by what makes its occluders (`Cast`, `CastNoMore`), with `ShadowsChanged` raised for the area of the canvas where what casts has changed. An occluder that comes into the game and is neither the terrain's nor a `BlocksLight` throws: nothing would tell the light's fields its outline. Its lights are added up once a frame for the room's rock and its air to read (`Fields`, `LightFields`, #4892). | Affect play. |
| `Weather` | `engine/world/` | Whether it rains out of doors, for show alone (#4331): decided at random as the session begins and again every `Lasts` (15 minutes) of real time, by the clock and not by the game's updates, from a generator of its own, never the game's random number. The session holds it (`GameSession.Weather`), so it outlasts the rooms; a room's rain (`ParticleRain`) asks it whether to fall where the room does not say it always falls. Nothing of play reads it. | Affect play. |
| `BodyGlow` | `game/samus/` | The light Samus's body gives off while it glows (#3999): with the speed booster, the screw attack, a pseudo screw attack, a shinespark or a crystal flash, a light from her middle in the colour her colouring gives her then (`SamusColours.Tint`, the mean of the colours it gives her at full brightness: the booster's blue, the pseudo screw attack's yellow, the spark's, the crystal flash's bubble's), so it follows her colouring update by update and goes out on a step of a pulse that shows her suit as it is; it casts the terrain's shadows and shows in the room's air. Through a shinespark, a crystal flash and the screw attack's spin (`Samus.BodyShines`) her body shines as a lamp does: shown at its own colours, the room's dark undone for it and no other light on it, so the flash's colours are seen as they are, bright and unclipped; its light is stronger and reaches farther then, a crystal flash's most. Samus reads which colouring her body glows with as she shows it (`BodyGlowShade`). A child of hers, made as she is, as `VisorLight` is. | Affect play. |
| `StepBubbles` | `game/samus/` | The small bubbles that rise from the floor where Samus's foot comes down as she runs under water (#4411): on each footfall of her stride (pictures 3 and 8), her feet in water, a few tiny rings rise slowly from the toe of the picture she shows, the lowest of its pixels the furthest the way she runs, and fade. Samus's, asked each update as she is shown; each burst is laid in the room where the foot came down, so its bubbles rise in the room and not with her or the view (#4740), just behind her (`RoomDepth.JustBehindPlayer`), and goes once they have faded. Its bubbles are drawn from a seed of the update it is made on, never Godot's own, so the same play shows the same bubbles every time (#4751). Presentation alone. | Affect play. |
| `KraidEyeGlow` | `game/bosses/kraid/` | Kraid's eyes alight (#3999): the pixels of his eyes in the picture his head shows now, as its emission map holds them in his eyes' own colours, drawn again over his head added on and unshaded with the world's dark undone, each in the colour its eye shows now (`Kraid.EyesShown`: red at rest in every band of his health, rising to yellow as they glow before he roars, white in a hit's flash), as bright as that colour's strongest channel squared, a glint white as bright as the brightest eye; and a light in the brightest eye's colour, shaped as the eyes spread out and softened, lighting only what is lit in front of the room (`BehindFront.Lit`), not the room's air or the background behind him, which showed a red light from nowhere (#4264). A child of his in his scene. Nothing glows as he dies. | Affect play. |
| `MotherBrainBeam` | `game/bosses/mother_brain/` | Mother Brain's great beam as it is drawn (#4711): the ray from her mouth that `MotherBrain` aims, each update in the next pure colour of the rainbow, laid over the room as a deep tint the room shows through, lit by nothing (Samus's light does not fall on it), and throwing its own light, in its colour, on the room along its length from lamps set along it. Her body, neck and brain glow in the colours they show while it fires (`SurfaceEmission`s of her scene, dark otherwise: she is `IDarkened`). The beam is a child of hers in her scene. | Affect play. |
| `CutAtRoomEdge` | `game/bosses/kraid/` | Draws its parent's pictures only within the room (#3999, presentation alone): each picture's rows past the room's top or bottom edge, as its rock is shown (thrown by a shake, `Terrain.Thrown`), are left out (`ActorVisual.ShowRows`), as nothing of a room is drawn past its edges. Kraid and the lint and nails he throws carry one: they wait below the room's floor and past its bottom edge, and his body stands there, which a display taller than the camera's view shows below the view. | Affect play. |
| `EngineLayouts.FillLike` (asset extractor) | `extractor/SuperMetroid.AssetExtraction.Rebirth/` | Blocks a layout is given that its level lacks, each a copy of another block of the level as it looks and collides (#4390). Kraid's ceiling strip ends short of the right wall on the cartridge; the gap is filled with the strip's last block, solid, so the ceiling looks whole and no hole opens where the cartridge's player cannot go. Each filled piece crumbles as the strip's own do, on the update one of the nine ceiling rocks breaks its block (a rock's "also" in Kraid's data), and a room where Kraid has been beaten takes them away with the rest (`ceiling_fill_clear`). |
| `SurfaceEmission` | `engine/actors/components/` | A thing whose surface gives off light: its visual's picture drawn again over itself unlit and added on, at the picture's own depth, with the world's dark undone for it so the surface shines at its full brightness, each pixel given as much of its own colour as its `Glow` asks, every pixel of a picture raised by the same share, so it keeps its hue and its shading, and the part of the picture drawn in front of the room's things glowing at that part's own depth too (a door's cap is that part: behind it the glow was hidden), and a light cast from all of it, shaped as the picture spread out and softened and spread twice as far again, in the picture's own colour, that shows in the room's air about it too (`AirLight.ShowIn`); a surface set in rock, as an elevator's pad over the blocks it rests on, casts that light from the open nearest its middle (straight up first, then left, right, down: `Terrain.OpenNear`), the light's picture still laid over the surface, as from inside the rock the rock's own shadow would swallow it all; it follows the visual from picture to picture and goes dark while the visual shows nothing. While it glows no other light falls on the picture (`ActorVisual.GivesOwnLight`, true while anything that glows of the visual says it gives light, `GivesOwnLightBy`), so a light on it does not pile onto its glow. It glows by the map of its pictures it names (`Map`, the emission map unless it names another; `ContentLibrary.LoadMapOf`, the map's name before the picture's ending), so one visual may carry two glows: the red ripper's flame, which lights what is about it, and its blue eye, graded as a pirate's and glowing by its own map (`eye`, the extractor's `Map`) with no strength, lighting nothing. A beetom's gem glows lighting nothing, green as it hops and red as it drains (the extractor's `AlsoColours`), its map kept as pictured and its glow following its colours, so it shows in the beetom's own colours. Samus's power bomb's purple glows so too, pulsing as pictured and lighting nothing (`PowerBomb`, its maps written for its pictures in every set of beams' folder: the extractor's `Below` and `Named`). A gate's lamp is found in its picture with the housing's front part laid over it, as it is seen: the column slides behind the housing, which in the picture itself covers the lamp in most of its moving looks. Every one glows and lights at the share every light and glow is given (`WorldLight.Given`, as much as the darkness is set to): nothing with none of it, as the cartridge's world shows no light of its own, all of its `Glow` and its `Strength` with the usual darkness or more (#4535, #4673); an enemy's faint glow is given as it enters the room (`Enemy.GlowFaintly`), or, for one unseen as it arrives, once it is seen (Ridley, as his body has come out of the dark, #4527); an effect that shows a creature is given it by what leaves it (`Effect.GlowFaintly`): Draygon's brood (#4601). It gives no light while its thing is dark (`IDarkened`), as a door held shut, which then takes the room's lights as anything does, and nothing until its first update has seen its thing. With `GlowsByMap` only what its pictures' emission maps show glows and a picture without one gives off nothing (a door's open look, its band alone). A door cap's scene has one, glowing by its maps: the extractor writes each cap's map as what of it differs from the cap in another colour in the same pose (the grey cap for a coloured one, the blue for the grey). One with no strength (`Strength` 0) shines and lights nothing about it: a space pirate's eyes. The glowing enemies (the face balls, the crawler of fire, the hand of lava, the lava horse, the jet rippers' flames, the pirates' eyes) carry one for each of their visuals, glowing by map, and the asset extractor writes the maps of their pictures alone (`EngineAssetWriter.EnemyGlows.cs`: all of a picture, or its glowing part's colours, found once and kept), so an enemy that shares their scene and has no maps (a crawler of rock, a plain ripper) gives off nothing. An eye door's eye glows by map too, its pictures in each set's folder (`InSets`), and so does a fireflea's glowing body; Kraid's eyes are the red of his maw, so the extractor keeps where they lie in each picture of his head (`Only`) and writes their maps ungraded (`Graded` false), in his eyes' own colours and the white of their glints, for `KraidEyeGlow` to colour. A gate's switch glows by map as a door's cap does, its map what of it differs from the switch in another colour on the same side (`EngineRoomObjects.WriteEmission`, given the switch's cells alone). The statue hall's guardians each have one over their visual, placed by the room generator (`sequences.py`), whose maps the extractor writes beside each look of their eyes: what of the brightest look is not as the darkest, with the glints in it, each pixel graded by its strongest colour against the eyes' brightest, squared, so an eye keeps its ring and its glint. A visual made clear (its picture drawn another way, as a blast in three dimensions) has nothing to glow. Samus's bombs are given one as they are laid (`Bomb`), glowing all over until their burst (a projectile's visual is named `Visual`, as every actor's is). The red ripper's flame glows where it lies in each picture, to its dark edge, its shell's highlight not (`Only` with ungraded colours). With `FollowsColours` its maps hold its pictures' colours as pictured, each shining in the colour its visual shows it as now, its changes of colours applied (`ActorVisual.ShownAs`, from `Recolouring.ShownAs`, read by the picture's map of regions), each shown as it is pictured with the world's dark undone for it, so the lines drawn across a surface stay as drawn and a look pictured dimmer stays dimmer (a power bomb's pulse, a beetom's dim gem), and its light takes the brightest of them, as strong as that is bright: the gunship's halves carry two that throw no light, its visor's greens shining as they are and its band of lights, pictured black in its own region, in the red its glow pulses to (the extractor's `InRegions`); the gunship throws the band's light down itself, in that red: from every pixel of the band light falls down, widening and fading as it goes, a soft fan spreading down from the band's whole length. It is dark while the lighting is switched off (`Look.Lighting`). A glow over nearly all of its picture (`GlowsAllOver`: no map, or a map glowing on nine of every ten of the picture's drawn pixels) gives its picture light of its own, and brings each pixel to exactly its own colour as pictured, as a surface that follows its colours does: a blue viola's face, its shading kept (drawn back up past its own colour as well, it clipped flat). A glow over part of a picture (an eye, a flame) leaves the rest of it lit by the room's lights and shines past its own colour, drawn back up by the world's shining. Every pixel of every picture is raised by the same share, so every picture of a thing shines alike (a fire chain's links). Its light (`GlowLight`) falls on everything lit but a picture glowing over part of it (`ActorVisual.GlowsInPart`): standing at the glow's middle, it fell hardest on that picture and lit its unglowing parts as if they glowed (a sova's legs). A glow can ramp with a hue (`RampsWithHue`): it glows as much as its colours are shown in that hue, colourfully, so the Golden Torizo's whole body and the gold pirates glow while they show gold and not as grey statues, flashing white or frozen. One glowing all over a fireball or a blast of fire shines past its own colours (`ShinesPast`), as a part's glow does. It follows up to 32 colours. A ramp is full once its colours are shown as colourfully in its hue as its pictures draw them, where they draw them so, or at half saturation where they do not: a gold pirate, pictured in a pale gold, glows fully as it is (#4244), and the Golden Torizo, pictured a grey statue, as before. A glow can need colours of its visual's shown (`GlowsWithColours`, the name they are shown under, `ActorVisual.ShowsColours` from `Recolouring.Shows`): a ninja pirate's whole body glows only while its dive-kick shows it in the gold wall pirates' colours (`NinjaPirate`, its "shade:gold" and "shade:own" cues, "gold_colours"), and not in its own pale metal (#4244). One may be dark while its enemy shows frozen (`DarkWhileFrozen`, `Enemy.ShowsFrozenLook`): a Metroid's shell, its own green kept over the frozen blue of the body seen through it, whose shine hid that blue, and its brain's own glow, which shone red over it; a second glow of the brain, following its colours and needing its frozen colours shown (`GlowsWithColours` "Frozen"), shines the frozen blue then (#4614). One may name colliders of its thing its light does not pass (`BlockedBy`): it makes a `BlocksLight` over each, on the mask its light alone takes shadows from (`BlocksLight.OwnGlowMask`), as Spore Spawn's shells stop the light of the throbbing lights in his mouth, which the extractor's glowing enemies give an emission map of their colours (#4401). A thing may be given a faint glow besides its own (`AddFaintTo`): all of its picture glowing faintly in its own colours, dark wherever its other glows already show (the red Waver's, #4336). One glowing over part of its picture leaves the rest unlit by its own light unless it `LightsOwnPicture`, as a power-up's orb does, whose shell showed darker than the wall its core lit (#4400). One may give way (`GivesWay`): dark while another glow of its visual lights the room from the picture shown now, one glowing all over or by a map that picture has; the glow of a picture drawn in place of an effect in depth gives way so (`InPlaceGlow`), shining over a fireball that has no glow of its own lit and over an effect's blast, whose own glow goes by maps its pictures have none of, where it had given way to that glow whether it lit or not and the blast took the room's dark. | Affect play. |
| `BlocksLight` | `engine/actors/components/` | A thing light does not pass (the experiment of #3999), as a closed door: an occluder over one of its colliders (`Blocking`), casting the room's shadows as the terrain's solid tiles do, while that collider is enabled. A door cap's scene has one, over its solid collider, so no light passes a closed door. It casts for its own occluder mask (`Mask`), which every light of the room takes shadows from but a door's own glow, which lies within it. One a glow makes for itself (`SurfaceEmission.BlockedBy`) casts for `OwnGlowMask` instead, which only that glow's light takes shadows from (#4401). It tells its outline, as numbers, to its room's light as it shapes itself (`Outlines`, a `ShadowOutlines` among `WorldLight.Casting` from its first update in a room until it leaves the game), for the light's fields, which make their lights' shadows themselves (`LightFields`, #4737). | Affect play. |
| `IDarkened` | `engine/actors/components/` | A thing that is at times dark (the experiment of #3999): while `IsDark`, what of it gives off light (`SurfaceEmission`) gives none. `Barrier` is one, dark while held shut (`IsSealed`), so a grey door does not glow; `MotherBrain` is another, her glows dark but while her colours go round the rainbow as she fires her great beam (#4711). | Affect play. |
| `ParticleRain`, `RealFog` (in the look of `HazeLook`), `HeatShimmer`, `RealWater`, `FallingSpores` | `game/effects/` | The experiment's weather and water (#3999), placed by the room generator (`tools/godot-rooms/fx.py`) in place of the cartridge's looks: rain as two sheets of thin falling streaks, a screen pixel wide (all drawn in one batch of lines, a faint tail and a bright tip each), swung now and then by a gust of wind, across the display and lit by the room's lights, each drop stopping where it comes down onto solid terrain with a splash of droplets thrown up and out (for the "rain" overlay; a drop that starts inside rock, under a ceiling, starts again unseen, and rain falls only within the room's sides: a drop past them is clear, and one blown in through a doorway starts again unseen; the generator places it in every version of its room but the escape's, and it falls always where its `AlwaysWhen` holds, the version in force before anything is recorded, and otherwise as the session's `Weather` has it, #4331; with its look switched off the cartridge's pictures show where its `CartridgeWhen` holds); fog as two layers of noise anchored in the room drifting past each other at the fog overlay's own drift (its `LookFile`), taking no light (for the "fog" overlay), or as a low haze (`Low`: the Bomb Torizo room's, the unpowered Wrecked Ship's, #4407) lying over the ground beneath each tile of the room and thinning away four tiles up, so a room of several floors has it on each (the look, its shader, its drift and its ground's form, is `HazeLook`'s, which the title's haze over its lab's floor, `TitleHaze`, shares, #4536; the title's green screens give off a flickering light, `TitleScreenLight`, #4537, the floor's picture drawn again in the light's colour fading from each screen and added on (a light of the renderer's own lights nothing in the title's layer), both laid on the title's turning floor from its data, with 3D effects and with the lighting on); a hot room's air bending what is already drawn, rising and stronger low on the display, read back from the screen, and behind the room's tiles what lies behind it wavering again, tighter and quicker, the screen read afresh for the nearer layer (`BackBufferCopy`) (for the backdrop's sway with lava or acid); and water seen through, losing the colours the water has not the deeper it lies, bent by noise that moves, with a net of light gathered by the surface playing near the top, what lies above faintly mirrored just under the surface, a soft brighter band just under it, and a surface swelling in slow waves drawn as a fine bright line with glints running along it; it takes no light itself, as it draws again all that lies behind it, Samus and what stands in front of her too, and a lamp's beam shows in it as in air (`AirLight`, at the depth it is thrown at, which the water shows through); the dark the world is drawn under is undone for it, as what it shows was darkened already; it darkens with depth down to a display's height below its surface, and no further, and water whose surface lies in the room's top row of tiles fills the room to its top and goes on up, as deep as can be wherever it is seen; taking its colours from the water's own picture and drawing across all the display shows (`Room.LiquidArea`, past the room's edges too, #4505) from the surface down. The water's level stays its liquid's, which its look hides and pairs with by the number the two are given alike. The Morph Ball lies as a 3D model in place of its item's pictures (`MorphBallInDepth`, which every item's scene carries and which leaves any other item's, #4935): a shining core within a shell seen through, its edge going from the band's blue to the rim's colour and its inside black, each in the colours of the look the item's timeline shows, drawn at the window's size where the picture lies. A face block, glowing, gives off a red light from a mask of what of its picture the glow recolours, from its middle and casting no shadow, as strong as the glow's level. A vent's steam is a jet of particles (`SteamJet`, in the Ceres steam scene): puffs stream out the way the vent's pictures point while its timeline shows the jet, from across the vent's mouth, fast and slowing to a stop about where the vent's own jet reaches, swelling, rising a little and thinning, and drift on and fade after, lying in the room as the vent does (they go with it as the room is shown scrolled or turned); the vent's pictures are made clear and are still what play reads. Spores fall as petals one by one (`FallingSpores`): the little petals cut from the spore overlay's own pictures (its look file, read as an `OverlayEffect` reads it), each tumbling through its shapes as the pictures step, drifting down at the look's drift, a little faster or slower each, and swaying, drawn as the look blends, behind the room where it says so; lying in the room (as Big Pink's do), they fill all of it from the start and fall through it, its bottom round to its top, so wherever the view goes they are already falling there, and only those about the view are drawn. None draws a random number. | Affect play. |
| `BoilingLiquid` | `game/effects/` | The look of a room's lava or acid (#3999), placed by the room generator (`tools/godot-rooms/fx.py`, `HOT_LOOK`) after each lava or acid that lies in the room and linked to it (`Liquid`), in place of the cartridge's tiled pictures; the liquid, its level and its moving stay the room's liquid's, which it hides and follows. In the colours of the liquid's own picture (the colour most of it is, and its brightest). Lava is thick molten rock in the original overlay's own colour, plain, added over what lies behind it as the original layer is (its liquid's `blend` is `add`), so what is under its surface (Samus wading in it) shows through, bent by the liquid's moving as water bends what lies in it (the one bend both share, `EffectNoise.LiquidBendCode`, warbling quickly enough to be seen as the liquid moving), small bright bubbles rising through its top. Its surface lies nearly still, too thick to wave, stirring only in a small, slow swell: its bubbles break it, swelling into domes all along it and bursting on their own beats, flinging glowing droplets that arc and fall back. Acid seethes: what lies behind it read from the screen (afresh, `BackBufferCopy`, as something behind the room may have read it first) and seen through it, tinted toward a sulphur yellow, with small bubbles fizzing up near the top and a froth along a bright surface. Both are drawn unshaded, so the world's dark (a canvas modulate) does not reach them, and give off light from lamps just over the surface, spread evenly along each stretch of it open to the air, each pool its own and one at the least however short (where the room's pixels put them, worked out again only when the surface moves, so they do not slide with the view; each flickering a little), each casting the terrain's shadows as every light does, so the rock about it is lit on the faces turned to it, along their edges, and Samus with it; shown in the air too. Its lamps stand only over stretches of its surface open to the air at least three tiles across: through a narrower gap (lying just under a floor of pillars) a lamp shone up in hard shafts across the room and lit only the pillars about that gap. Lying under a floor of posts (the Crateria Super Room's acid), a lamp stands under the middle of every gap between the posts, open or closed above, found from the columns where no tile is drawn on most of the height over its resting level; each rises and falls with the surface over the same place. Its lamps are placed for its resting level, never its tide: placed at every height of its surface, the tide opened and shut the gaps and the lamps went on and off with every swell. Elsewhere they are spread along its surface. A stretch of surface narrower than 48 pixels (`NarrowestShadowed`) casts no shadows from its lamp, and one within half the lamps' spacing (`LampsApart`, 128) of the lamp before it has none: the Green Bubbles Missile Room's many little pools no longer light the room with dozens of shadowed lamps (#4212). The lamps under the gaps between a floor's posts cast shadows. | Affect play. |
| `HeatGlow` | `game/effects/` | The glow of a hot room's rock (#3999): the room generator places one in every room that runs the heat colour effects (`tools/godot-rooms/fx.py`, `HEAT_COLOURS`; one for each condition they are present under) and links it to them (`GlowsWith`), and each shows its colours on it as on the room's tiles (`IRecoloured`). The asset extractor works out once, for every layout of a room that runs a heat effect and each such effect, which pixels of the room's blocks are in a colour the effect changes in any step, from the blocks, their maps of regions and their parts drawn in front (`EngineAssetWriter.HeatGlow.cs`), and writes them beside the layout: `<layout>.<effect>.glow.png` for what lies in parts drawn behind the room's things, `.glow_front.png` for what lies in parts drawn in front (the glowing vines of Norfair's rock are such parts). The glow reads them plain (`ContentLibrary.ReadPicture`), shines each over the tiles at its own depth (the second at `RoomDepth.TilesInFront`), added on and unshaded so the world's dark does not reach it, and softens both into its light on the graphics card, across then down in two viewports drawn only when what glows changes, a light with no shadows (the rock's own) that falls on the rock about it and on Samus and shows in the air. Each softening finished is cut to what of it is lit and cast about the map's middle, where the light stands (`LightPictures.Fitted`, `LightPictures.Cast`, #4714); one with nothing lit leaves the light off until one has. The light holds a picture of its own, into which each finished softening is read back from the viewport, and is handed it again on the update after the softening is drawn: a light keeps a copy of its picture, made as it is handed one, so a glow whose softening was drawn after its light was laid threw nothing (#4327); and a light handed the viewport's own picture held its frame 17 to 120 ms each time, where reading it back takes one to four (#4326). Each effect's glow pulses with how bright its step shows its colours against the pictures' own. A tile glows only while it shows the picture it showed as the room began (`Terrain.TilesChanged`, `Terrain.PictureShownAt`): a block broken or taken away, or a tile a patch changes, glows no more and its light goes with it, until it shows that picture again. Leaving the room, its softening's second pass lets go of the first's picture before their viewports are freed. A step of a colour effect that swaps no colours, from an effect that is running, keeps the glow at full rather than ending it: Mother Brain's room's red orbs at the peak of their pulse (#4252). One that throws no light (`Throws` false) makes no light and no softening of one, nor does one whose maps, as written, hold no glowing pixel (a pixel shown, in a colour): a tile glows again only as it was written, so it could never light, and its light, the room's size, cost all it fell on (#4714). One that glows red as shown (`GlowsRedAsShown`: the escape's red flashes, `RED_FLASH_COLOURS`, as `RedFlash`) draws its pictures through `RedAsShown`, the extractor having written the pixels a step turns clearly red (`TurnedRedGlow`), so the room shines red in a flash, as strongly as it reddens, and not between (#4284). The red lights of Tourian's halls (`TOURIAN_LIGHTS`) glow and throw their light, outside Mother Brain's room, where they shine lighting nothing (#4337); they are placed as `ThrobbingLights`, with a `ThrowStrength` well above the rock's (2.2), as each is a few pixels whose light, softened, is spread thin, and the walls about them are near-black metal. Spore Spawn's room's throbbing blue star holes (`SPORE_HOLES`) glow and throw their light as `GlowingHoles`, with a `ThrowStrength` of 12, their cobbles about them near-black blue (#4327). The statues' hallway's pillars' flashing red lights (`BEACON_LIGHTS` in the rooms of `BEACON_ROOMS_THROWING`) glow and throw their light as `FlashingLights`, with a `ThrowStrength` of 20 (#4337); the same effect's tube lights in Red Brinstar's walls shine, lighting nothing (#4386). The generator's `GLOW_KINDS` names each kind of glow and the properties it is placed with. Mother Brain's room places the escape's red flashes her death starts, those that recolour the room's own pictures, waiting until she tells them to start, with a `RedFlash` over them; the extractor writes their steps and what glows of them for the rooms whose population places her body (`PaletteFxRoomShades.SpawnedByEnemiesIn`, #4341). What a level draws behind itself glows the same way (#4394: the veins of Double Chamber's background, which the heat pulses, give off light): the extractor writes, from the level's background blocks (`EngineLayouts.LevelBackgroundOf`), `<picture>.<effect>.glow.png` and `.glow_front.png` beside the level's background picture where any of it glows, and the glow finds them for each of the room's backdrops (`Backdrop.PictureNamed`), draws them under the backdrop laid as its picture is (`Backdrop.DrawLaid`, the part in front at `RoomDepth.BackdropInFront`) and throws their light from where the picture lies, so both scroll with it. | Affect play. |
| `DistantRain` | `game/effects/` | Rain far off behind the room, a sheet of `ParticleRain`'s (the experiment of #3999): fine, faint, slow streaks drawn just in front of the backdrop and behind the tiles and everything in the room, falling straight down, untouched by wind and ground, moving with the view a share of the way as distant things do, out of reach of the room's lights as the backdrop is. The rain makes it. | Affect play. |
| `DrippingWater` | `game/effects/` | Water dripping from a ceiling, in place of the drips the cartridge draws there as blocks (#4389): the asset extractor draws those blocks with nothing and lists where each drip hung beside the layout (`<layout>.drips.json`, `EngineLayouts.Drips.cs`): its tip's column at the ceiling's tile edge; and the room generator places one in each room whose layout has the list. At every other one, half of them (the owner's: fewer drops, not slower), a bead swells, lets go, falls faster as it falls and splashes where it comes down on solid ground, a drip hanging within rock falling clear of it first; lit by every light, her visor's too; its timings from a generator of its own, never the game's random number. Presentation alone. |
| `ShotsInDepth` | `game/effects/` | Samus's beam shots and her charge in three dimensions (the experiment of #3999): a scene of its own at the window's size, added onto the room at the depth of what is launched. Each beam shot she fires is modelled from its picture (`ShotModel`); it stands where the picture does and turns with it (`ActorVisual.ShownMirrored`), and casts its most coloured pixel's colour into the room as a light. The blasts her weapons leave (each beam's burst, the missile's, the super missile's and the bomb's explosions, a shot's spark on what it cannot hurt: her shots' pictures named for an explosion, and the dud shot's) are designed effects of their own (`BlastInDepth`), each lighting the room as it flares and fades. While she charges, the flare at her cannon is built from its own pictures (`FlareInDepth`): by the stage its glow picture names, the ember a small sphere in the beam's colour, the glow a lighter one with a small cross of points, the white ball a white sphere in a shell of the beam's colour, the starburst a white core in a shell with eight points; its points (four at the glow, eight at the starburst) spike out a new random way and length every update and flicker, a ball of energy spiking out all ways, never a still cross; and the sparks of the closing rings are motes in the room: each time a ring begins again from its widest, a small glowing sphere in its colour is born where each of its pixels is, and lives in the room from then on, drawn toward where the cannon is now (strongly close by, not at all past its reach), taken in at the cannon or shrinking away once it has lived its life, so standing she gathers them in and running she leaves them behind. Its spheres, points and shell are pushed in and out by the same moving noise as a blast's orb, as strongly for their size; the burst at her cannon as her grapple beam leaves it is its starburst in the beam's colour. The shots', the blasts' and the flare's pictures are made clear, not hidden, so play reads them as before. Samus makes it. A hyper shot cycles through the rainbow: its body washed in the colour and its light that colour. As a room is set up it draws one blast of each kind for two frames at the middle of the view with its layer clear, then frees them (`BlastInDepth.WarmUp`), so the first bomb's burst does not stall play (#4198). | Affect play. |
| `EffectNoise` | `game/effects/` | What the 3D effects share to look organic rather than sterile, as the owner found the Fune's fireball does (2026-11-30): a smooth 3D value noise for shaders and `churn`, two octaves of it moving with time, which pushes a surface in and out: each of Samus's beam shots keeps its own shape and is only not quite smooth about its outside (pushed a little, cut into rings along its length so it bends whole, its edge a little ragged, its colours stirring slightly), as the owner asked ("a little bit of not-smooth around the outside", not a redesign); each blast's orb and fireball has an amorphous, moving outline; and the flame (`Flame`): a strip round at its head and narrowing to its tip, its edge licked ragged by noise moving along it, its colour a heat from its deep colour through its middle one to its hot one, the Fune's fireball's. | Affect play. |
| `SpitInDepth` | `game/effects/` | What an enemy spits, drawn in flight as a designed 3D effect (#3999) in `ShotsInDepth`'s scene of shots, its picture made clear: a Fune's or a Namihe's fireball, a white-hot core of blue fire in a blue shell with a tail of blue flame streaming behind it the way it flies (a flame shader of its own), licking and flickering; an eye door's spit as it forms and flies, a ring of blue energy tightening and filling into a pulsing ball white at its heart, as its pictures go. Its colours are its picture's (brightest, most coloured, darkest); each lights the room in its colour, flickering. The eye door's spit's burst on the room and its cloud of fire when shot are blasts (`BlastInDepth`: energy in its blue, and fire). Which it is comes from its picture's path. It lies in a scene of its own behind all the room's things (`RoomDepth.BehindAllThings`), so a fireball comes out of its spitter's mouth, not over its face. The Fune's fireball is, in the owner's words (2026-11-30), an example of a perfect "reimagining": a sprite's meaning designed anew in three dimensions, not a copy of its pixels, the way every effect of the experiment is to be made. Ridley's fireball (`Blaze`) flies any way, its tail behind the way it last flew; Phantoon's flame (`Flame`) burns upward, as large as its picture is tall; a Draygon cannon's shot (`Orb`) gathers as motes where its picture's sparks lie and flies as an orb white at its heart in a shell of its green; a rinka (`Ring`) is a ring of fire as large as its picture, turning slowly, with nothing over its middle; and the energy enemies leave is drawn as the eye door's spit is (`Energy`). An enemy or a pickup drawn so (a rinka, the energy it leaves) lies in a scene of its own at the depth it stands at (`ShotsInDepth`), not behind all the room's things: a rinka stands in front of the room's tiles, over the pipe it comes out of. Mother Brain's blue ring is a thin hoop of cyan energy, white-hot along its middle, as large as its picture as it spreads, tilting as it flies, lighting the room more widely as it grows (#4427); the pieces of the beam from her hand are a fire of their own, redder and fiercer than any other, balls of boiling red fire about white-yellow hearts with flames licking up from them, as large and as hot as each picture's stage, lighting the room in their red (#4428). | Affect play. |
| `PowerBombInDepth`, `DustCrumble` | `game/effects/` | A power bomb's explosion drawn anew (#4320, the experiment of #3999), in place of the cartridge's oval and its glow, which show again with effects in depth switched off. `PowerBombInDepth`, which the bomb makes as it is laid, reads the bomb (`PowerBomb.FuseLeft`, `BlastShown`, `ShownOvals`, `ShownGlows`, `DownOf`) and nothing else. Over the fuse's last 24 updates the picture within the blast's full reach (its largest oval) is drawn in toward the bomb, more as the fuse runs out: each point shows what lay further out, most toward the bomb, with a faint purple gathering at its middle. From the blast's first update the pinch is let go from the bomb outward: its release ripples out as a ring over 20 updates to 1.4 full reaches, the picture swinging to and fro about the ring and the pinch still held beyond it until it passes (#4385); while the cartridge's first quick sweep of its oval plays only the ripple shows. Then a ball of fire fills the explosion, as large as the cartridge's oval as it grows and as bright as its glow (against the glow's brightest) as it fades: a sphere seen face on, drawn by a canvas shader, its outline pushed in and out by the moving noise of `EffectNoise`, its surface churning flame from white-hot where it faces the viewer through yellow and orange to red toward its edge, purple at its rim, lighting the room as it burns. Both are drawn over everything of the room (`RoomDepth.Overlay` and above), the bending reading the screen back (`BackBufferCopy`). An enemy the blast kills crumbles to dust where it died (`DustCrumble`, begun by the bomb as its hit destroys the enemy): each of its pictures as it showed them (`Enemy.Visuals`, `ActorVisual.ShownOffset`, `ShownMirrored`, in its colours) comes apart as a drained corpse does (`RowCrumble`), three of the crumbling's steps an update, dust falling from its foot; its death's remains (`Enemy.LeftRemains`) are not seen meanwhile, and `ShotsInDepth` makes no blast for them. It lies among the room's nodes only to be drawn: nothing of play reads it, and the death's drop, place and timing are the cartridge's. It goes once nothing of it is left and the remains are gone. | Affect play. |
| `BlastInDepth` | `game/effects/` | One blast of Samus's weapons, or an enemy's death, as a designed 3D effect (the experiment of #3999), built from what its pictures mean, not from their pixels, and timed over the blast's whole life: an energy burst (each beam's, in the beam's colour, and a shot's spark on what it cannot hurt), a small bright orb swelling outward crackling with arcs (a moving noise over its surface), throwing sparks in a bright flash with a halo, then thinning to a shell that dims away; a missile's explosion, a white-hot fireball with yellow flame at its edge (a turbulent flame shader) cooling through orange to purple smoke, its embers scattering and dying; a super missile's, the same fire bigger and longer, throwing off a white-hot shockwave ring that races outward and cools to purple as the fireball burns out; a bomb's, a green plasma charge flashing white, pulsing with a darkening heart, then a ring of green energy going out with sparkles. An enemy's death is fire too: a small one's, and a small explosion's, the missile's fireball; an enemy's usual death the super missile's, fireball and ring; one Samus's touch kills, a cluster that bursts white-hot and flings four small fireballs out on the diagonals, arcing down as they fall, shrinking and cooling to embers and ash; and a puff of hot smoke a big death scatters, a small fireball that rises, swells and cools from white-hot through yellow to nothing, throwing no sparks. Which blast comes from its first picture (a missile's begins on its spark, a super missile's on its fireball), how far through its life from how long it has burned against how long its pictures last; its sparks, embers and smoke are particles thrown out flat across the screen. `ShotsInDepth` places it (an effect's, a shot's, and an enemy's remains', which play its death), makes its picture clear, and gives it a light in its colour as strong as its flash and as wide as it reaches. A picture begins a blast by its own name or by a twin's (`ContentLibrary.TwinsOf`): a picture with the same pixels as one of a blast's, wherever it comes from (a boss's explosion cut from an effect of its own). `WarmUp` makes one blast of each kind, so `ShotsInDepth` can draw them, unseen, as a room is set up: the first blast of each kind no longer stalls the game while its shaders are made (#4198). | Affect play. |
| `BoltInDepth` | `game/effects/` | A bolt of lightning in a 3D scene (#3999): energy crackling from one point to another along a jagged path that jumps to a new one every few updates, in one of its shapes (`BoltInDepth.Shape`): a zigzag of even teeth that still shivers (a pirate's eye beam), or a tightly bound bundle of three thin, erratic bolts (the grapple's line, as its picture is: a sharp kink every pixel or two, thrown forward and back along it as well as across), re-jagged every update, each flickering on its own, short sparks forking off; a ribbon facing the camera, white-hot along its core and its colour in a soft glow, added on, with a glowing knot at its end where asked. `ShotsInDepth` lays Samus's grapple beam as the dancing bundle from her cannon to the line's end (`SamusGrapple.ShownLine`), in the line's colour, over everything of the room, with lights along it; and each space pirate's eye beam as a zigzag across its picture's length, in its colour, flickering as its picture goes bright and dim, the flare at the pirate's eye before it a knot alone, with its light. Their pictures are made clear, not hidden. | Affect play. |
| `ShotModel` | `game/effects/` | A shot's picture modelled in three dimensions (the experiment of #3999), the picture the reference, not the geometry. Each separate piece of it is given a smooth form by what its pixels make: a bar (long, or a block filling the rectangle it spans) a cylinder lying along it, square at its ends, and one whose colours repeat every few pixels along it a bar of energy: a tube glowing in its colour, going to its rim colour at its edges, with a thin tube of its brightest colour inside seen through it as a bright line, and a bolt zigzagging over its face, a zig and a zag for each repeat, crawling along it; a piece whose brightness climbs steadily to one end (not one inside a ring) propelled, a bullet with its nose at the bright end and a jet of flame from its back, puffs in the picture's own colours left behind as it flies (`ShotModel.Dress` gives a body its mesh and its jets); a star (arms reaching well past the notches between them) a sphere with a cone along each arm; a ring (closed about an empty middle of more than a few pixels) a torus, what lies inside it modelled on its own; anything else a sphere, each as large as the piece. Every form is coloured from the picture itself: its colours spread into its empty pixels and enlarged smoothly, laid on from the front, then shaded as round with a shine. `ShotsInDepth` uses it. | Affect play. |
| `TerrainShadows` | `engine/world/` | How light meets a terrain's solid rock (the experiment of #3999), from two of its pixels' sets. What stops light going on past it (`Terrain.BlockingPixels`) is whatever stops Samus, whole: a solid tile, a block solid now, a slope on its own side of its line (the owner's, 2026-12-05: "nothing that blocks samus should allow light _out the other side_"), save glass, which stops her and lets light through (`Terrain.LightPasses`, the room generator's `fx.GLASS_TILE`: Maridia's glass tube and the Wrecked Ship's glass domes, "Baiscally only glass because... glass"); with it the rock drawn where she passes, an open tile drawn as the room's rock (a picture the room shows mostly on its solid tiles, a block's tiles counted as neither, which its layout writes past its first as open tiles: counted as open, Gauntlet Entrance's pillars of blocks made their pictures the open's, and the solid tiles at their feet were lit as the air over the acid, #4580; a false wall Samus passes through, so the rock beside it shows no lit edge that gives its secret away, #4324) where its picture draws rock, and a slope's rock drawn past its line, so a rough ledge built of slopes is lit about its own drawn outline (#4334), save a slope whose picture covers its open side whole, which draws the open there itself. A picture's rock is its drawn pixels save those of a piece of the room's wall: a tile picture is drawn of pieces a quarter of a tile square, as the cartridge draws them, and a piece the room shows on more open tiles than solid ones and slopes (a block's tiles counted as neither), turned any way, is the wall wherever it lies, as the dark of the Landing Site's cave drawn in a quarter of a ledge's tile beside its rock (#4334). The clear pixels a tile's picture leaves within rock, the seams between its stones, stop light as the rock about them: taken for the open, light went into the rock along them, as deep as they ran (#4558, #4555). A solid tile drawn as nothing that the X-ray scope reveals (a seen picture of its own) is a secret the room keeps, a ledge of nothing in the open air (Blue Brinstar Boulders'), and light passes it as the open: stopped there, Samus's light was cut off in the empty air and gave the ledge away (#4587). What is lit as rock (`Terrain.SolidPixels`) is that, less what is drawn as something light falls on through and through though it stops light going on past it: the statues built of tiles (`Terrain.LitThrough`), and a solid tile showing the open's picture, a hidden wall drawn as the cave wall behind (Crocomire's room's skeleton wall), lit as the cave wall beside it (#4398), except in a room with no picture of rock at all, whose solid tiles are its rock (Ceres Ridley's); and a solid tile a patch lays over an open one showing what the open one showed, the open made solid, lit as the open (the unseen walls holding Samus in the giant Metroid's room, which show nothing, #4616); and a solid tile's clear pixels that reach a side of it against the open room through clear pixels are the open room's, the cave wall showing through them lit as the wall beside it, where those shut within rock are rock: the Morph Ball room's pedestal, drawn narrower than its tile, showed a dark outline in her light (#4563), and a tile's shape so reads the tiles beside it, worked out again with theirs as they change; a slope's shape and a picture's rock are worked out once each. Every pixel lit as rock has its distance to the nearest open pixel measured once (a chamfer distance), and from it come `Depth`, how deep into rock each pixel lies as a share of `Reach` (8), over which the light on rock fades (`TerrainLight`), and the occluders, two kinds: over every solid pixel at least `Reach` deep, traced as outlines, so light goes no further into rock than it is seen to; and the outline of what stops light, wound with it on its right and casting only on its far side (`FarSide`), so light that has gone into it stops where it would come out again and nothing beyond a thin wall, a step, a block's corner or a statue is lit (each outline is traced whole, a loop or a line meeting the room's edge, and is cast as lengths of at most `MostCorners` (128) corners meeting end to end, as Godot triangulates each occluder's corners at a cost growing as their square and the shaft's longest outline took 21 ms whole (#4326); the room is kept in square patches (`PatchSize`, 256 pixels), each outline traced patch by patch as lines ending where a patch does, the next patch's edges going on from there, so a change of the room's rock (a block broken) has the depth measured again only about the patches whose rock changed (`DepthReach` pixels about them, no nearer open pixel changing it) and only the patches whose outlines changed traced and cast again, the same to the pixel and the edge as built whole: built whole, a block broken in the Wrecked Ship's main shaft held its update 50 to 140 ms (#4326): a room has a few dozen, as each occluder keeps buffers on the graphics card and each light draws every occluder near it into its shadows every update; a run or a rectangle each was thousands in a large room and ran the handheld out of graphics memory). While the room is shown turned (`Room.ShownTurn`: the Ceres shaft tilting) the occluders turn with it. The terrain makes it as it first enters play on the main canvas and has it follow its tiles (`Follow`), which builds it again only when which tiles are solid changes, not each time a block's picture steps. The terrain of a room made ready ahead of its entering (`Terrain.LoadAhead`) has it built whole on a worker thread, the pixels' work alone (the depth, the shut specks and each patch's outlines traced, which read and write its arrays and no node), its depth and occluders made once the room is entered (`Terrain.Settle`, `Finish`, #4938); a follow asked meanwhile finishes it first. It answers whether light meets rock at a point (`StopsLightAt`, through `Terrain.StopsLightAt`, once built: `Terrain.HasShadows`), as the shadows were last built and as they are turned now. Before the rock's outlines are traced, every enclosed speck of open space no larger than 64 pixels (`LargestSpeck`) is filled as rock, so a room of bubbly rock casts its shadows from a few hundred outlines, not thousands (#4197, #4212). | Affect play. The rock's depth is measured from the open pixels nothing is drawn on in front of the room's things (`Terrain.CoverAt`, #4391): a rock's face against a pipe, a machine or anything else a tile Samus passes through draws in front takes no light from behind it, as a face against more rock takes none, while light still passes the drawn tile; a face against what such a tile draws behind, the room's wall behind (Crocomire's room's cave), faces the open and takes light (#4399). The rock's black outline against the open room (`Terrain.OutlinePixels`, #4396: a solid pixel drawn black beside, across, down or slantwise, an open pixel nothing is drawn on) is taken as the open, depth none: on the cartridge it shows as the black behind the room, and here the air glows over it as over the air beside it, so no black line stands between a pipe or a ledge and the lit air. Its shadows follow the pictures the tiles show (`Terrain.PictureShownAt`), from which what covers the open and where the outline lies both follow. It tells each patch's outlines, as numbers, as the patch is cast (`Outlines`, a `ShadowOutlines` among `WorldLight.Casting` from its first frame in a room until it leaves the game), for the light's fields, which make their lights' shadows from them themselves (`LightFields`, #4737). |
| `TerrainLight` | `engine/world/` | The light on a terrain's tiles (the experiment of #3999): the tiles drawn again and added on, each pixel the light falling on it faded by how deep into rock it falls (`TerrainShadows.Depth`), strongly at the surface and evenly down to none `Reach` pixels in, so even dark rock shows a skin of light; a clear pixel of a tile takes none. It is no item Godot lights (#4892): the light is read from the world's fields where the pixel is drawn (`LightFields`: how much stands over it, `Kind.Over`, and which way it comes from, `Kind.Way`), and taken as its picture's surface faces: all that stands over one facing whoever looks on, more of what comes from the side one turned towards it faces, in the colour of the light there; no light is left out and no count of them is capped. It works out the room's pixel from where on the display it falls (the room's place on the display handed to it each update). While the terrain is lit its tiles and the solid part in front take no light themselves; it makes one for the tiles and one at their own depth for the solid part in front, which takes every light, her visor's too (`BehindFront.Lit`, #4465). It makes a third over the part in front of every tile with a shape of its own, solid, sloped or a block (`Terrain.FrontTiles.Shaped`), that lights only what lies in the open (`TerrainLight.Lights`, `Part.Open`, by every light, her visor's too): a slope's or a block's eight-pixel front piece holds some of the cave wall's open pixels beside the rock, and those are lit as the wall beside them is; lit only about the rock's outline, a piece drawn whole showed a dark square in the lit wall about a rough ledge (#4334); an open tile's part in front is no wall and is not lit through (falling sand lit through took her visor's light, #4416). A turning floor's lights only what lies in rock (`Part.Rock`). The open part in front (the foreground's open tiles: grass and weed and machines she passes behind) is lit about its outline only (`EdgeLight`), every light in the room lying behind it; the room's own open tiles with pictures (a wall she walks in front of) lie in no rock and take all the light on them. Tiles the terrain names `LitThrough` (the Chozo statues built of tiles, which the room generator names) count as open to light, so light falls on them through and through. A room's turning floor is a picture of its rock too (the Ceres shaft's walls and ledges): it has one of its own (`TurningFloor.Lit`, handed the depth by `Terrain.LightAlso`), which lights only what of the picture lies in rock, read where the pixel lies with the floor level. A solid tile or block that draws nothing stops no light (`Terrain.SolidPixels`): light follows what is drawn, and the blank solid gaps between a floor's posts let the light through. How a picture's surface faces, which every light reads (`ContentLibrary.ReadSurfaces`), is read past the picture's edge as its mirror within, so a tile's edge rises or falls no more than its picture does there: read as the edge pixel again, a dithered sheet of falling sand rose steeply at every tile's edge and every light on it showed a grid (#4416). | Affect play. |
| `EdgeLight` | `engine/world/` | The light on what stands in front of the room's lights (the experiment of #3999): a thing drawn in front of the player, a picture's front part, the open tiles in front. What it lights is drawn again, black, and added on, with a light function that fades the light by how far inside the picture's outline the pixel lies (read from the picture's own clear pixels about it, eight ways out to `TerrainShadows.Reach`, a pixel's size taken from the picture itself, as the handheld's light function has no other), so it is lit about its outline as rock is about its face, and only on the side of the outline that faces the light (the ways the clear pixels about it lie); a clear pixel takes none, whatever colour it keeps; what it lights takes no light itself. A tile's picture counts as going on past its edge. Her visor's light never falls on what it lights, nor on the air over the tiles in front (`BehindFront`). A tile's picture is read on past its edge from its own other side, wrapping round, so a repeating sheet such as falling sand goes on into the next tile with its holes: taken for covered, every tile's edge showed darker, a grid. | Affect play. |
| `BehindFront` | `engine/world/` | Light thrown from among the room's things, behind the room's front: Samus's visor's, from inside her helmet. It lights what is lit and drawn behind the front (`BehindFront.Lit`: the room's tiles and mid-ground, a turning floor, the things that stand at their own depths) and shows in the room's air there (`AirLight.Mask`), its shadows falling on the air too (`BehindFront.ShowInAir`: an item takes a light's shadows only where its own mask is among those the light casts shadows for; her visor's cone in the air, lighting the air without casting its shadows on it, went on through every wall, pillar and block, #4558), and the face of the rock drawn in front (the solid part of the tiles in front), as every wall takes it: kept off it, most of the rock showed no edge where her light met it (#4465); and never what else is drawn in front of the player: the open part (`EdgeLight`: a doorway, a tube she passes inside, grass), a thing that stands in front of her, and the air over the tiles in front (`AirLight.FrontMask`, which every other light shown in the air reaches, `AirLight.ShowIn`). | Affect play. |
| `GlowLight` | `engine/world/` | The light a glowing surface throws (`SurfaceEmission`, a room's lamps set in its tiles: `TileLamps`), shaped as the glowing picture spread out and softened and spread twice as far again (`ShapeOf`, `Reach`, `Make`): it falls on everything lit (the room's tiles, its things, what is drawn in front of the player: `BehindFront.Lit`, `EdgeLight`, the solid part of the tiles in front) and shows in the room's air, but not on a picture lit by a glow of its own over part of it, whose other light it still takes. | Affect play. |
| `LightPerPicture` | `engine/world/` | A light shaped as a picture that changes as what throws it goes from picture to picture (`SurfaceEmission`, `KraidEyeGlow`): one light for each picture it has been given, kept with that picture, the one for the picture shown on and the others off. Godot packs every light's picture into one atlas and builds it again, whole, whenever a light is handed a picture not packed, letting go of a picture no light holds: one light handed picture after picture had it built again at nearly every change, 11 ms each time in a room whose heat glow lights it (#4326); kept with their lights, the pictures stay packed and the atlas is built again only when one is first shown. | Affect play. |
| `LightPictures` | `engine/world/` | The shapes a light is cast in, made once and shared (the experiment of #3999): a soft round glow (`Round`), a cone (`Cone`, a lamp's or the visor's) and an even wedge (`Wedge`, a searchlight's), each thrown rightward from its point, drawn whole in a picture 512 pixels square about it (`DrawCone`, `DrawWedge`) and handed out fitted to what of it is lit (`Fitted`, #4714): Godot pays for every pixel of a light's picture that falls on what it lights, black or not, and casts its shadows over all of it, so a picture is cut to the smallest rectangle holding every pixel that is not exactly black, grown by a pixel where the picture has room. A cone's or wedge's point must lie within what is kept, as Godot casts a light's shadows from where it stands across its picture. `Cast` hands a light a fitted picture, its scale and its `Offset` together, the offset the kept part's middle from the point at that scale (Godot does not scale a light's offset), so every pixel falls where the whole picture laid it and the light stays where it stands, as its place and height shape how it falls on rock. The visor's beams, the Morph Ball eye's wedge and a heat glow's softened light are cast so. The round glow is not fitted: its disc fills its square. | Know what casts its shapes. |
| `FittedPicture` | `engine/world/` | A light's picture cut to what of it is lit (`LightPictures.Fitted`, #4714): the pixels kept, where in the whole picture they were cut from (`Within`), where the light stands in the whole picture (`Point`), whether that lies within what was kept (`HoldsPoint`: a light that casts shadows must, one that casts none, as a heat glow's, need not), and how far the kept part's middle lies from it (`MiddleFromPoint`). | Place a light itself: `LightPictures.Cast` does. |
| `Look` | `engine/world/` | The two kinds of the lighting's looks that can be switched off on their own (`WorldLight.Switch`), as the player's settings have them: the lighting (`Lighting`: the room darkness, thrown light, shadows, glows, lit doors, the visor's light and the darkness under water) and the effects drawn in depth (`InDepth`: shots and blasts, real water, the warble, the heat shimmer, boiling liquids, rain, fog, spores and steam). Off, each leaves the game as it looked before that work. | Affect play. |
| `SparkInDepth` | `game/effects/` | The Wrecked Ship's sparks drawn as a designed 3D effect (#4224) in `ShotsInDepth`'s scenes, at the depth each stands at, built from what their pictures mean (electricity leaking from broken machinery), the pictures made clear and still read by everything of play: a spark crackling is a white-hot knot where the electricity jumps, arcs of lightning lashing out of it a new way every few updates (`BoltInDepth.Discharge`), and a spray of hot sparks, short streaks drawn along the way they fly, thrown out every way and falling, white-hot cooling through its colour to nothing; a large crackle reaches further, with more arcs, and bursts out a shower of sparks as it begins. A spark it drips, falling or skittering along the floor, is a hot glob with a short arc spitting off it, shedding sparks behind it; the trail of pictures a falling spark leaves is made clear, its sparks standing in for it. Which it is comes from its picture's path (`SparkInDepth.Of`); its colour is its picture's most coloured; each lights the room in it, flickering. With the effects drawn otherwise than by their pictures switched off (`Look.InDepth`), the spark's own pictures show. | Affect play. |
| `TerrainLayer` | `engine/world/` | One of a room's layers of tiles, each at its own depth and lit as its kind is (the experiment of #3999), from the back: the mid-ground, the open tiles with pictures, walls the player walks in front of (`RoomDepth.MidGround`); the wall, what is solid, slopes and blocks (`RoomDepth.Tiles`); and the foreground, the part of a tile's picture drawn in front of what stands in the room (`RoomDepth.TilesInFront`). In front of the mid-ground and the wall lies the room's air (`RoomDepth.Air`, `AirLight`), glowing only where there is no rock, so a lamp's beam shows over the mid-ground and over the open part of a rock's edge tile alike. The terrain makes the three (in the editor too) and draws nothing itself, draws its tiles on each as they are now, colours them as it is coloured, and makes their lights: the wall's and the mid-ground's take the light faded into rock (`TerrainLight`), the foreground's solid part too, its open part about its outline (`EdgeLight`). | Affect play. |
| `TileAtlas`, `TileChunks` | `engine/world/` | Drawing a room's tiles in few draw calls (#4081): every picture the room's tiles show, and the part of each drawn in front, packed into a few pages, each a texture of the pictures, the maps of how their surfaces face and their maps of regions laid out alike, each picture in a cell with a border of its own edge pixels (`TileAtlas`, packed as the room loads and as a block first shows a new picture, the pages sent to the graphics card once a frame); and each pass over the tiles (the layers, their lights, the front's edge light and air, a door's lit tiles) drawn in pieces of 16 tiles square beneath the node that gives it its look (`TileChunks`), so that Godot leaves the pieces off the display undrawn, and a change to some tiles (a block breaking, a tile stepping to its next picture) draws again only the pieces they lie in, as the terrain finds by comparing what each tile shows with what was drawn (`Terrain.PiecesChanged`). A light that reads past a picture's edge reads where its cell lies (`EdgeLight.Cells`). | Change what a tile shows: the terrain says that. |
| `AirLight` | `engine/world/` | The room's air, as a lamp's beam shows in it (the experiment of #3999): a faint glow where a light falls through the open room, none within rock (`TerrainShadows.Depth`, so it never shows through a tile's rough edge), at its own depth (`RoomDepth.Air`), in front of all the room's tiles and behind what stands in the room, so a beam shows over a wall the player walks in front of and over the open part of a rock's edge tile alike. It is no item Godot lights (#4737, #4892): Godot works a light out again for every lit item at every pixel, and the air, lit whole by every lamp, was the dearest of a room's layers. It is one rectangle the room's size, added on at the air's depth, that gives back a share (`Glow`) of the light the world's fields hold for the air at each pixel (`LightFields.Kind.Air`), where the room is open, by what every light is given (`WorldLight.Given`). A light is on the air by its own bits, as it was (`Mask`; a lamp is shown in it by `ShowIn`, which also has the lamp cast its shadows on it): none is left out and no count is capped, where Godot hands one item 15 lights and drops the rest. It reads the rock turned with the room as the room is shown turned. The terrain makes it, and makes the air over the tiles' pieces drawn in front apart (`FrontAirLight`), which Godot lights still. | Affect play. |
| `FrontAirLight` | `engine/world/` | The air over the pieces of a room's tiles drawn in front of the room's things (at `RoomDepth.TilesInFront`), a slope's and a block's alike: their pictures hold some of the cave wall's open pixels beside the rock (a tile's picture is in front by pieces of eight pixels square), and the air glows there as the room's air does over the wall beside them (`AirLight`), nowhere in rock; without it each such piece showed as a black box at the rock's edge. It is drawn in pieces beneath it (`TileChunks`) and lit by Godot as every lit thing is, by the lights that reach `AirLight.FrontMask`, their shadows with them: it lit 1.2% of a display's pixels at most and cost nothing measurable (#4716), so the room's air's own pass (#4737) leaves it as it was. The terrain makes it. | Affect play. |
| `LightFields` | `engine/world/` | The world's lights added up once a frame (#4892), for what of a room is lit over the whole display: its rock (`TerrainLight`) and its air (`AirLight`). Each light is drawn once, as rectangles added on (`FieldLight`, `FieldBeam`), into pictures the display's size divided by `Divisor` (4) each way, whatever size the game's own pixel is shown at, and what is lit reads the pictures where it is drawn, between their pixels, and works out no light of its own (`Reader`, which hands a look its pictures once and each frame where on them a place on the display lies, `PictureScale`). The pictures hold more than 8 bits a colour, so that many lights over one pixel add up without reaching a top. There is a field for each thing read of the lights (`Kind`): `Air`, the light as it is, of the lights that reach the air; `Over`, the light by how steeply it stands over the pixel, and `Way`, which way it comes from across and down by how bright it is with that brightness beside it, of the lights that reach the rock (`LitBy`: `AirLight.Mask`, `BehindFront.Lit`). A light is in a field when Godot would have handed it to an item that carried those bits (`Reaches`: one of the bits, enabled, shown, not the editor's alone); none is left out and no count is capped. A light it cannot draw throws where it is found: one that is no point light, one not added on, one that lights only some depths or layers, one whose picture is a piece of another. It looks after everything else of a frame has run (its `ProcessPriority`), so a light made, moved or switched late in a frame is in that frame's fields, and it has what casts shadows followed then (`ShadowOutlines.Follow`). A field that holds no light is drawn once more, empty, and then not at all; with the lighting switched off (`WorldLight.Shows`) none holds any. Nothing is read back from the GPU. The world's light makes it (`WorldLight.Fields`), one for the world. The room's things, the rim of what is drawn in front (`EdgeLight`) and the air over the tiles in front (`FrontAirLight`) are lit by Godot still. | Affect play. |
| `FieldLight` | `engine/world/` | One light as the light's fields hold it (`LightFields`, #4892): a rectangle in each field it reaches (`FieldBeam`, `BeamIn`), made the first time it reaches the field, over the light's own (`Covers`: its picture's size by its `TextureScale`, about its middle, moved by its `Offset`, which is not scaled), and the one row of shadow distances all of them read (`ShadowRow`). It keeps two rows, each for where its light and each thing that casts within its reach stood when it was made, and makes one again only when they stand as neither row holds or an outline within reach has changed (`ShadowsChanged`): a room that shakes throws its rock between two places, and each place has its row, so a shake makes none again after its first two frames. A light whose rectangle lies off the field draws nothing and makes no row (`Follow` says whether it draws), as Godot leaves out a light off the picture; neither does one that casts no shadow on anything it reaches. | Affect play. |
| `FieldBeam` | `engine/world/` | One light's rectangle in one of the light's fields (`LightFields`, #4892), standing and turned as the light is, drawn unshaded and added on. Each pixel adds what its field holds of the light (`LightFields.Kind`), worked out from the light's colour by its picture's, darkened where the light's shadows fall as Godot darkens it; the light's `Energy` is not in it, as the looks that read the fields never read it. The picture is read as Godot reads it from its light atlas (with linear filtering, the outermost half texel fading towards nothing, colour and alpha alike) and as the numbers it holds, through a sampler of the look's own, so that every renderer adds the same. A light that casts on what reads its field (`TapsOf`: its `ShadowEnabled`, and one of the reader's bits in its `ShadowItemCullMask`) reads a row of shadow distances (`ShadowRow`) by Godot's own lookup (canvas.glsl, 4.7.2): the row's quarter by the way the pixel lies from the light, 1, 5 or 13 taps as its `ShadowFilter` says (another filter throws), a texel and its `ShadowFilterSmooth` more apart, towards its `ShadowColor`. Only what has changed of a light is handed to its look. | Affect play. |
| `ShadowRow` | `engine/world/` | One light's row of shadow distances for the light's fields (`FieldLight`, #4737), laid out as a row of Godot's own shadow atlas is: four quarters of `rendering/2d/shadow_atlas/size` / 4 texels (a size with no four whole quarters throws), each texel holding the distance along its quarter's axis, as a share of the light's far distance (`Far`: its rectangle's diagonal and a tenth more), to the nearest outline its middle looks along, or the far distance itself where it looks at none. `Make` makes it on the CPU from every outline that is shown, casts for the light's shadow mask and lies within the far distance along either axis (`Reach`; `ShadowOutlines.Near`), and sends it to a texture of one float a texel; nothing is read back. `Weigh` fills a length as a GPU fills the triangles Godot draws for it (rasterizer_canvas_gles3.cpp, canvas_occlusion.glsl): Godot's own matrices in single floats, each end's place snapped to 1/256 of a texel, a texel filled when its middle is at or past the left end and before the right, the distance's inverse running evenly between the ends, and a length culled by which way it faces the light as its polygon's cull mode says. Made so, the air's light drawn the display's size was Godot's within 1 of 255 (#4737, steps 4a and 4b). | Affect play. |
| `ShadowOutlines` | `engine/world/` | The outlines one thing casts shadows from, kept as numbers for the light's fields (`LightFields`, #4737), which makes its lights' shadows itself from the outlines Godot is given: each occluder's corners in the thing's own pixels, which side of it casts and the occluder mask it casts for (`Line`), every length of them (`Length`: each corner to the next, the last to the first where it is closed) kept by where it lies, in cells of 64 pixels, so that a light weighs those within its reach alone however large the room (`Near`). The thing that makes the occluders tells it what each part of them is as it makes them (`Tell`, in place of what the part held; `Forget`): `TerrainShadows` a patch at a time, `BlocksLight` its one rectangle; no occluder is asked anything while the game plays. Where the thing stands and whether it is shown are read once a frame, as the light's fields look (`Follow`, `At`, `Shown`, `Casts`): Godot tells a node it has moved only after every node's frame, a frame late. `Changed` is raised with the area of the canvas where what casts has changed (a part told again, the thing shown or hidden), and not when the thing moves: a light's row is kept by where each thing within its reach stood (`FieldLight`). | Affect play. |
| `PixelText` | `engine/ui/` | Drawing words in a `PixelFont`, a character to a cell and line under line; showing only the first so many characters; laying each line at the left, middle or right of its width. Every word the game shows is drawn by one. Words a screen lays where the cartridge spelt them (`PlacedWords`) are each one at its place; words the cartridge laid in the middle of what they are written on (`PlacedWordsData.Centred`) keep their middle where the words of the language whose layout is used have it (`GameText.Layout`), moved by half the difference of their widths, so a translation's longer words stay in the middle and the cartridge's own languages lie as the cartridge laid them (#4834). | Hold the words, or draw in anything but its font: with none, words given it cannot be drawn. |
| `TypedText` | `engine/ui/` | A `PixelText` showing its words one character at a time with its sound, for every letter or every so many; going on to the next line takes no time, and a set number of characters at the start may each be followed by the next at once. It says when all of it shows, and when the wait after its last character has passed as well. | Hold the words; they come from `GameText`. |
| `Cinematic` | base in `engine/ui/`, each one in `game/cinematics/` | A scripted sequence with no gameplay. It is laid out on the standard screen; on a wider display what lies past its edges is seen, and a cinematic that keeps something there to bring in later hides it until then, as the descent to Zebes hides its gunship until it flies. Each is a `GameMode`. One that waits on the player reads what they are doing this update; one that shows remembered play steps a room of its own from recorded input. | Run gameplay rules of its own. |
| `HoldToSkip` | `game/cinematics/` | The opening's hold to skip (#3034): a small circle in the screen's lower right corner that fills while shoot or start is held and, held five seconds in a row, says the opening is over; the opening asks it each update, and holds nothing to it under TAS SYNC. | Read the input itself. |
| `CinematicSprite` | `engine/ui/` | One thing shown in a cinematic: a picture at a place on the screen that plays a timeline, drifts at a speed (round a loop, if it has one), and is over when its timeline has played out. Its cinematic steps it and acts on the cues it reports. Its picture can be shown with some of its colours changed (`IRecoloured`), so a cinematic or a menu plays steps of colours (`ColourSteps`) on it: this game's title brings its logo and copyright up so, each one picture. | Decide what its cues mean. |
| `WidePicture` | `engine/ui/` | A picture of the standard screen that can be shown again beyond its sides (`SidesBeyond`), repeated as stars are, [ABC][ABC][ABC] (#4518), so it reaches on across a wide screen: the menus' space and Zebes seen from space (#4435), as a cinematic's sprite does by its visual's `ShownBeyond`. Where only a strip of each edge may be shown again (`RepeatedWidth`: the stars at the sides of the menus' picture, its planet in the middle), it is shown as if repeated with its middle left out, [AC][AC][ABC][AC][AC]: beyond its left edge its right edge's strip and then its left edge's, in turn, and beyond its right edge its left edge's and then its right edge's; one strip again and again repeated its stars a strip's width apart, close enough to be seen at once (#4518). A visual shows its picture beyond the screen repeated too, or turned over against its edge, [CBA][ABC][CBA], where it says (`ActorVisual.TurnsOverBeyond`: the ending's clouds). | Know what it shows. |
| `MosaicPicture` | `engine/ui/` | A `WidePicture` that can be shown in coarse blocks, each taking the colour of its top-left pixel. | Anything else. |
| `SpaceBeyond` | `engine/ui/` | Stars over the display's columns beyond the standard screen's sides, never over the screen itself, a picture repeated out to the display's edges and down its height (#4518), moved as the screen's own stars move (`Scroll`): a cinematic's space where its picture of space has more than stars at its edge, as the vortex's nebula (#4435). | Know what is in the standard screen. |
| `GradedView` | `engine/ui/` | A view of its own shown through one grading of its colours, as a filter on a camera gives a scene one look: whatever is put on its `Stage` is drawn into the view's own picture (a Godot sub-viewport), at whatever depths its things lie and on whatever layers they make, and each colour of the picture is shown as the colour of a ramp nearest it in brightness (`Grade`); the view's own tint then tints the whole, so a fade of the view comes after the grading. It is a view and not a `CanvasGroup` because Godot gathers into a group only what is drawn at the group's own depth, and a room draws its tiles, its backdrops and the player each at a depth of their own (#3456). This game's opening sees its flashbacks through one, so that the room, Samus, her shots and what she meets are each shown as they are anywhere. It covers the whole display, and lays its stage out on the standard screen as what is beside it is. | Knowing what is on its stage; changing exact colours of one thing, which a thing's own `Recolouring` does. |
| `GameHud` (base) | `engine/ui/` | Being what is shown over play: kept on screen by `PlayingMode`, presented once as play begins and told to show things as they are as each room is set up and after each update. The `GameDefinition` names a game's scene of one. Its controls (#4627, #4814) are `ScreenControl`s, places on the screen that fingers hold (`ScreenControl.HeldBy`, the controls laid over play) or the pointer presses for the update it is pressed on them (`ScreenControl.PressedBy`; one that presses the same anywhere on it is an `AreaControl`, the HUD's own parts), shown and held only over play the player plays (`ShowsControls`; a demo's is a recording's, #4835): play is played with what they hold (`WithControlsHeld`), newly pressed where the fingers did not hold it in the update before and on every press of the pointer, and `PlayingMode.UpdateInput` gives that input to what the update makes, as this game's pause reads whether it was asked for from the HUD's energy. This game's HUD presses the pause from the map's part of the strip, the pause on the equipment page from her energy's, and from each item's icon the choosing of that item, as a Classic item button chooses it; and lays over play on a touch screen the controls of its `TouchOverlay`, while TOUCH CONTROLS shows them (on Android with no controller, until set): CLASSIC, the cartridge's controller, each button holding what the Touch Mapping page maps it to or what the player has on its control; or MODERN, a stick of three zones (the inner turns and aims, the middle moves, the outer runs) with shoot and jump. | Know what a particular game shows. |
| `Hud` | `game/hud/` | Showing energy, ammunition, the selected weapon, the minimap and, during an escape, the countdown; its places and pictures come from its data file. The strip keeps to the display's top, however tall the display. On a display wider than the standard screen her energy (tanks, reserve sign) keeps to the display's left edge and the minimap to its right, each part of the strip's picture moving with what lies on it; the rest stays in the middle. Under the minimap lies the picture of a cell that shows nothing; the countdown is its label and three pairs of digits about one place. | Change any of them.  |
| `TesterAssists` | `game/assists/` | The old game's tester's options, which are not the cartridge's: the settings (`AssistSettings`), kept in a file of their own outside any save and the options, and what each does. Energy left at one where it would be gone, and a shinespark that does not end for want of it; ammunition never found at none (a round lent for Samus's update and taken back); the full inventory given and every item's place counted taken (`ItemLocations`, which the room generator lists); the way to Tourian open; the bosses, Shaktool's path and the eye doors back as a save is loaded; an escape's countdown held at one second; and the maps showing more than was found. Each is asked where it acts, by `Now`, which gives nothing while a demo or the opening plays. They are changed on the options menu's debug page (`OptionsMenuMode`), which the options do not list and item select on the pause screen opens alone (#4572), and are the machine's, not layered as the player's settings are. | Assist a recorded demo or the opening's scenes of play. |
| `GlitchBeams` | `game/assists/` | The glitch beams, a tester's tool on the debug page (#4585): the spazer and the plasma beam switched on together, which the pause screen keeps apart, alone (the VAR Beam, the owner's design, #4624: its shots are black with white highlights, `VarBeamLook` in their scene, and destroy whatever they harm with one hit, plain or charged, the extractor writing each enemy's reaction as a hit taken as many times over as its health needs), with the wave beam (the Chainsaw), the ice beam (the Spacetime Beam) or both (the Murder Beam). One is on while its beams are the ones switched on of those four, so no more than one is on at a time; switching one on gives her its beams and switches the others off, and switching it off switches the plasma beam off. |
| `Recorder`, `IRecordedPlay`, `AttractPlay`, `AttractMovieGame`, `MoviePlay`, `Recording`, `IFrameSink`, `FfmpegVideo`, `FrameHashes`, `RoomIndex` | `game/tools/recorder/` | Rendering the game as a video: the scene `godot/record.ps1` runs in a 1920 by 1080 window, a fixed sixtieth of a second a frame (`--fixed-fps 60`) and as fast as the machine draws, recording itself (`Recording`): each frame read back after it is drawn and handed to each of its sinks (`IFrameSink`): ffmpeg (`FfmpegVideo`), which encodes it losslessly with the first HEVC encoder that opens (`hevc_nvenc` or `hevc_amf`, the graphics card's own, or `libx265`) as the game goes on, or, with `-Hashes`, in place of the video and its sound, the SHA-256 of its pixels, a line a frame (`FrameHashes`), drawn without the line over the picture, so two recordings of the same play show whether anything drawn changed and from which frame; and the game's sound mixed an update at a time through Godot's own playback of each sound (`MixedSoundOutput`, the director's output in place of its players), the script putting the two together, or with `-Lossless` keeping them as made (lossless video, FLAC sound, in Matroska) to be cut and joined before their one lossy encode, or in the codec `-Codec` names, which must be given wherever the recording is encoded: `VP9`, a WebM in the codecs and at the rates of the stream YouTube serves most viewers of the game's 1080p60 footage (VP9 at 1309 kbps, Opus at 130 kbps, one pass of libvpx), so its re-encode stays in the same format, for a video to upload; or `H264`, an MP4 to watch and review (H.264 at a constant quality on the graphics card's encoder, one pass, AAC at 192 kbps), quick to make; and beside it an index of its rooms (`RoomIndex`, `<out>.rooms.json`): each stretch of the video's frames spent in one room, or under a mode with no room in play, in order, with its frames and seconds, to find and cut out a room's part. What it plays (`IRecordedPlay`, one update a step, its loop fitted to the window as the game's own start fits it, `GameLoop.FitToWindow`) is one of four. Three are games begun as switched on, on an empty folder of saves (`UnattendedPlay`), each pressed by its own input and held to the cartridge's play (TAS SYNC) or not as it says. The attract sequence (#4071, `AttractPlay`), held to the cartridge's play, nothing pressed: the title's opening, the title at rest, and, left alone, its demos, gone through straight (`AttractMovieGame`, the game hosted another way by `SuperMetroid.Hosting` as a recording's host is, its demo schedule `DemoSchedule.StraightThrough`: every set, those of a completed game too, one after another with no return to the title between them, or the first so many with `-Demos`), stopping on the first black update after the last demo, before the title begins again. The ending by itself (`-Ending`, `EndingPlay`, `EndingGame`), nothing pressed, to its sign-off at rest. The showcase of the look's settings (`-Showcase`, `ShowcasePlay`, `ShowcaseGame`), played as the game plays, not held to the cartridge's: a script of presses, each made once the game is ready for it (the title at rest, `TitleMode.IsAtRest`; the options; the saved games; the difficulty) and a while after, goes from the title's opening into the options' graphics page, switches the 3D effects off and on, takes the darkness from where it starts down to none, up to its most and back, returns to the title, begins a new game on NORMAL after showing HARD, and presses A through its opening, stopping on the first update the game is played on. Or a recorded movie (`-Movie`, `MoviePlay`), played as the movie runner plays it (`MoviePlayback`) and checked against the cartridge as it goes, to its end or its update `-Until`; it plays on where the game differs, the recording being of what the game does, and says where it first differed. Either is drawn with the lights or without (`-NoLights`), the 3D effects or without (`-No3D`), and at a darkness (`-Darkness`), the player's own settings (`RecordedLook`, which sets them in the game's options). `record.ps1` starts Godot with the SDL hints of `tools/no-controllers.json`, so a recording reads no controller and a controller dropping off USB cannot freeze it (#4754); `tools/on-hidden-desktop.py` starts every run it carries the same way. | Change how the game plays: the game it renders is the game, with none of the tester's assists. |
| `MovieTiming` | `game/tests/movies/` | A recorded movie played through the game drawn, not headless, every frame timed (#4326, #3747): the scene `movie_timing.tscn`, one update a frame as the movie runner plays it (`MoviePlayback`), on past any difference from the cartridge, nothing recorded. Each frame drawn is a row of a CSV: the movie's update and the game's, the room or mode, and the work of the frame in milliseconds: the game's update, what every node does after it before drawing (the presentation's processing), the CPU's drawing of every viewport and the GPU's (each measured by Godot, the GPU's read a frame or two later), the time from frame to frame, the garbage collector's pauses, and the lights on (counted, with the viewports measured, every 30 frames; a viewport freed since, its room left, is not asked for its times). `--from N` plays undrawn, many updates a frame, up to update N, so a long movie is timed in parts; `--until N` stops after update N. Run with `--audio-driver Dummy`. | Affect play. |
| `OptionsMenuMode` | `game/menus/` | The Godot game's own options menu, none of it the cartridge's: a first page listing a page for each kind of setting (graphics, controls, gameplay, audio and text; the tester's debug settings are a page apart, opened from the pause screen; the cartridge's special settings, ICON CANCEL and MOONWALK, on the gameplay page and its language on the text page, which opens the list of languages, which the cartridge keeps with each file, and the game with the player's other settings, #4460, #4647), each a row for each setting with what it is set to, in the look of the game's own menus (`OptionsMenuLook`: the options' backdrop, background and cursor, a heading wrapped in the cartridge's heading frame drawn as wide as its words, and words in the cartridge's white lettering drawn as text, as Godot draws text: labels in fonts made of that lettering, `game/fonts/`, each lettering a `LabelSettings` with the cartridge's shadow; `MenuRows`, a page's rows, main entries in the large lettering and sub-items small under them, a character in, as the file select's SAMUS DATA and DATA CLEAR, the cursor in the middle of a row's slot a character left of its name), with the options' sounds; a page may open another under it (the controls' MAPPING page, whose rows take buttons by `ButtonMapping`; GRAPHICS is a page of openers alone, one for each kind of its settings: LIGHTING, the lighting's rows; FILTER, a row for each preset the player's mods give (`FilterPresets`) under a SEARCH that narrows them, the one chosen saying ON, or CAN'T USE where it cannot be drawn (#4927); and on a computer DISPLAY, the window's rows and RENDERER with IN USE under it, and while a renderer chosen is other than the one the game started with (`Renderer.AwaitsStart`), a notice that it is used from the next start and RESTART, which keeps what was set, saves the options and starts the game again (`Renderer.StartAgain`)), and a page with more rows than fit on the screen shows the stretch of them that holds the row chosen, moved on only as far as that takes. Come to from the title's OPTIONS (`TitleMode`, #4461), and leaving back to the title at rest, it sets the player's settings (`Options.Settings`, kept in the options' file); laid over the pause screen, the third page of the pause screen's ring (`IPageRing`), turned to with L and R as its other pages are (item select opens nothing there, #4553), it sets the same, saving them as it is left (#4647), and there its first page holds every setting itself, a group for each kind (GRAPHICS, CONTROLS, AUDIO, TEXT, GAMEPLAY) and QUIT TO TITLE, drawn as a page of the pause screen (`PauseOptionsLook`, #4692). What a page holds (`OptionsPage`, its rows `OptionsRow`) and what the presses do are the menu's; how it is drawn is its look's (`IOptionsLook`): as the pause screen's page, or as lists (`ListedOptionsLook`) at home and over play that is not the pause screen. A look changed shows at once (`ShownSettings`). A row held as it is for now is greyed out: with ENABLE LIGHTS off, DARKNESS is held at 0, VISOR LIGHT (how strongly Samus's visor cone shows in the room's air, 70 as it showed before it could be set) where it is, and 3D EFFECTS off, the effects in depth being lit by the lighting (`PlayerSettings.InDepth`, #4517). At home it is laid over a picture of the game (`GraphicsPreview`, #4293): play of the Landing Site, Samus on her gunship, set up and played until she stands with every sound turned away and its HUD hidden, then played an update for each of the menu's while the Lighting page shows it, with nothing pressed and every sound turned away, and shown again over the whole display as the window is fitted. The Lighting page hides the options' backdrop and background (their backing, a node the menu shows or hides as a whole) and shows the picture over the whole display (#4453), its rows standing further left on a shade (`RowsShade`, see-through black from the display's left edge to a line) beneath the cursor, so the picture changes as each look is changed, the darkness and the visor's cone with their sliders; a row may ask for blasts while it is chosen, and 3D EFFECTS does: a missile's blast and an enemy's explosion go off in turn either side of Samus, in depth or as the cartridge's sprites as the row has it (#4452). Over play there is no picture: the game itself is beneath the pause screen. TAS SYNC is switched off at once, but on only from a page of its own that says what it does and why (`menu_tas_sync_notice`) and asks for TURN ON, BACK leaving it off; going back from it returns to the row it was asked from (#4828). | Change anything of play itself. |
| `OptionsPage`, `OptionsRow` | `game/menus/` | A page of the options menu and its rows, as the menu makes them from the settings as they stand: a page's name, which is the name of its heading's words and by which rows open it and pages are opened under it, the same in every language (#4834), its heading as shown, the page it is opened under, and what its look is told of it (where a list stands its settings, whether the game is shown behind it, the words under its heading and at its foot, the words above its rows, and the
name of the row it is left by); a row's name, what it shows and how a step changes it, whether it is held, the page it opens or what confirm does, the button it binds, and what a look draws it by (on or off, a level from none to full, its group, a sub-item, the row a page is left by); and its name as every look shows it, a row that opens a page marked by a ">" after its name (`ShownName`, `OpensMark`; the game's fonts carry the glyph, added for it). | Draw anything, or hold a setting. |
| `IOptionsLook` | `game/menus/` | How the options menu is drawn: told the page shown, its rows and the row chosen, then each time the settings change, the cursor moves and an update passes. The menu chooses one as it is come to. | Decide what a press does. |
| `ListedOptionsLook` | `game/menus/` | The options menu drawn as lists in the look of the game's own menus (`OptionsMenuLook`, `MenuRows`), with the picture of the game beneath a page that shows it (`GraphicsPreview`, `RowsShade`): at home, and over play that is not the pause screen. | Know the pause screen. |
| `PauseOptionsLook` | `game/menus/` | The options menu drawn as a page of the pause screen (#4692), after the mock-up a player drafted for it, from the pieces the extractor cuts from the pause screen's own pictures (`pause.json`'s `options_page`, given by `IPageRing.OptionsPictures`): the frame and grid across the display, the page's name in the frame's top as an area's is, and the rows in boxes framed as the equipment page's, one for each group, headed with its name in a field of the box's black; its words in the pause screen's white, without the menus' shadow. The boxes stand in as many columns as the widest lets fit, all as wide, each column filled in order and spread evenly; where they overrun, they scroll beneath the frame to show the row chosen, and the page is laid out again when the display's width changes. A row on or off is the equipment page's label, lit or dim; any other is a bullet and its name, a level shown as a slider (a minus, a line in the words' white with a knob of the two brackets side by side, and a plus; the sliders of a box in one column), a setting between the brackets of the reserves' mode, a box's brackets in one column, their setting at their right. A sub-item has no bullet: a line in the lit label's colour comes down from the row above and turns to an arrow at it, and it shows its setting between the brackets whatever kind it is. A bullet, a label's included, stands a pixel above its cell, beside the row's letters. The equipment page's selector's outline, without the lamp it lights in its left cell (`options_selector.png`; the lamp rode the cursor over each row's bullet or arrow, #4745), stands about the row chosen; the bar of buttons is the pause screen's own. | Decide what a press does. |
| `IPageRing` | `game/menus/` | A screen whose pages turn in a ring with the options menu as one of them: the pause screen, whose R and L turn map, equipment, options forward and back, the cartridge's turns kept as they are so that only the presses the cartridge does nothing with reach the options (#4438). The options menu, laid over it, hands it each update's input, and it answers with the page that input turns to by its own buttons; and it gives the options page its bar of buttons (#4464), which the options page shows at the foot of the screen in place of its first page's EXIT row, its rows standing above it; and the pieces and backdrop the options page is drawn with as its page (`OptionsPictures`, `Backdrop`, #4692); and how its pages fade as they turn (`PageFade`), by which the options page fades out to be turned from and in when turned to, the screen's black "loading" update between, as the screen's own pages do; turning from the options, it is handed the way (`TurnedFromOptions`) once the options have faded out. The pause screen's bar names, beside L and beside R, the page each turns to: the map's and the equipment's lit buttons, or CONFIG, a plate of the game's own art (`game/pause/options_button_plate.png`, #4746) as wide as they are, its word written over it in a bitmap font of the game's own (`config_letters.fnt`, #4829). | Know the options menu's pages. |
| `PlayerSettings` | `game/settings/` | The game's own settings, each named with its default and read through the session's layers (`SettingValues`): one on or off (`FlagSetting`: the lights, the effects in depth), a level in steps (`LevelSetting`: the darkness, as a share of the lighting's usual darkness of 50 of 100, its default 40 (`DefaultDarkness`, lighter than the usual), in steps of 5, so 100 is twice the usual for a bright screen (#4565), none while the lights are off), or a time in minutes or off (`MinutesSetting`: the ending's clear time, in place of the time played), or a file of the player's by its place in a folder, or off (`PresetSetting`: the filter's preset), or a language (`LanguageSetting`: the name of one of the files of the languages folder, which are the languages offered, stepped through in order of their names, English until set; each file says which of the cartridge's two languages it is built on, `cartridge_language`, whose pages the cartridge's options mode shows and marks the row of, and whose Japanese subtitles and second titles it shows, #4834). The music's and the sound effects' volumes are levels (`MusicVolume`, `SoundVolume`). TAS SYNC (`TasSync`, off by default, on in every harness that plays recordings of the cartridge) holds play to the cartridge's (`CartridgePlay`). Each is set by the options menu, one set shared by every game (#4647). Hard mode is no setting but a fact of the game (`HardModeRules.Fact`), chosen as a new file is made (`DifficultyMode`) and kept with its save, a save made before v2.0.0 having kept it among its old settings (`SaveData.OldSettings`, taken up as it loads); `HardModeRules` says its rules: everything VARIA's hard mode does (the damage she takes doubled before her suit, spikes, lava and acid with it; her shots' damage halved, rounded up; a Missile drop halved), its refill at save stations, and no energy dropped. | Hold what a setting does. |
| `CartridgePlay` | `game/settings/` | When play is held to the cartridge's frame for frame: TAS SYNC on, or one of the title's demos or the opening played, which are recordings of the cartridge (`PlaysRecording`, which also leaves the tester's assists out). Then play goes by the camera's view (`SuperMetroid.PlaysByDisplay`, `GameSession.PlayView`), and each option that changes what happens in play is set aside where it is asked (`Allows`: the option on, and play not held): VARIA's fast doors (`DoorTransitionMode`: the view squared two pixels an update, the scroll's step taken twice an update), fast elevators (`ElevatorPace`), no item fanfare (`NoItemFanfare`), respin, speedkeep, infinite Space Jump, Redux's cooldowns and hard mode among them; a mod that changes play, a physics profile among them, is set aside likewise (`InstalledMods.Layers`). | Hold any option's own rule. |
| `SamusRulesData`, `SwitchedRules` | `core/.../Values/game/samus/`, `game/samus/` | The rules of how Samus moves that the cartridge has not and a physics profile may switch on (#4859), each named, all off in the game's own data (`SamusValues.Rules`); and what each is made of, with the address Super Metroid Redux's patch writes it at: the backflip's lift, the spark's restart, the instant bomb, the Super Missile's recoil, the spring ball's roll, sand's pull (`SandPull`) and the pass through a frozen enemy (`PassesFrozenEnemy`). Samus asks her rules where she does each thing (`Samus.Rules.cs`); a value the cartridge has too is the profile's, in its data, not one of these. | Hold a value the cartridge has, or a profile's settings. |
| `ControlStyle` | `game/settings/` | The control STYLE (#4295, a `ChoiceSetting`: one of a few named choices): CLASSIC, the cartridge's controls with a SELECT button for each item, a quick toggle beside its item select; GBA, the same, the item chosen in her hand only while ARM is held; MODERN, each item on a button of its own that uses it at once, the X-ray scope and the grapple beam for as long as it is held. It reads the item buttons as the shot or the run for play (`Interprets`, which answers `GameDefinition.InputOfPlay`); Samus's choosing goes by it (`Samus.Controls.cs`, where AUTO RUN, #4290, holds her run). Where play is held to the cartridge's the style is Classic with no item buttons. | Choose anything itself. |
| `ButtonMapping` | `game/menus/` | How buttons are bound to actions (#4294), by the cartridge's controller settings: the next button pressed on a row becomes its action's, a swap where it is one of the cartridge's controls', the item buttons, ARM and the player's four directions on controls of their own (#4747), and the standard buttons put back. Start's button is no row's. The options menu's Mapping page under CONTROLS binds by it, a row confirmed taking the next button pressed, the D-pad's too (Start stops it waiting), and, where play is held to the cartridge's, so does the cartridge's own page of buttons (`OptionsMode`), whose rows take a press at once and so take no button of the menus' directions, and whose first page otherwise has no row for them. | Show anything itself. |
| `ControllerSetup` | `game/menus/` | The making of a layout of the player's own for a controller Godot reads wrongly, from the Controls page's ADVANCED (#4753, Windows only): the controller picked by the first button pressed on one after CONTINUE, each control asked for in turn as Godot gives the controller (`LayoutCapture`), and the layout kept in the options, through which `ControllerInput` reads controllers of that kind from then on | Reading controllers' presses for any other page (`ButtonMapping`) |
| `ItemMessages` | `game/menus/` | The item messages written out (#4480 to #4500), answering `GameDefinition.WritesMessage`: the item's name over the instruction manual's description and, where a button uses it, how, in the control style set (#4295; AUTO RUN's own words for the speed booster). Each action named in the words is drawn as the cartridge's glyph of the control it is on, or, on a control of the game's own, as the bound button's name, named and drawn as the Mapping page names and draws it (`ButtonMapping.NameOf`, `OptionsMenuLook.Words`), since the cartridge's lettering lacks characters a name can hold (an axis's "+"); `{icon}` is the item's icon. The tanks of ammunition, the Energy Tank and the Reserve Tank are written out for the first of each kind alone, the amount it expands holding no more than it added; every later one shows the cartridge's message, its line under the title (#4523, #4569, #4588), and so does every item with ITEM DESCRIPTIONS off (#4787). | Lay the words out (`MessageLettering`). |
| `NoItemFanfare` | `game/settings/` | VARIA's no item fanfare (#3026): the short sound each item plays in place of the fanfare, its message's hold of 32 updates, and message boxes that keep the sounds playing; answers `GameDefinition.AnnouncesItem` and `MessagesCutSoundsOff`. | Play the sounds itself. |
| `ElevatorPace` | `game/objects/elevator/` | How far an elevator moves each update of a ride: the cartridge's speed every way, or VARIA's fast elevators (#3027): 3.5 pixels an update leaving upward and arriving, a flat 3 leaving downward that stops 24 updates into the door's passage. | Move anything itself. |
| `ShownSettings` | `game/settings/` | The session's service that shows the looks as the player's settings have them (`Look.Lighting`, `Look.InDepth`, `WorldLight.Darkness`), every update of play and at once as the options menu changes them (`Apply`), with whether the controller is read while the window is not in focus (BACKGROUND INPUT, #4720, off by default: Godot's `Input.IgnoreJoypadOnUnfocusedApplication`), how the sticks and triggers are read (#4747): DEADZONE, how far one is pushed before what it is bound to is held, Godot's own for an action by default, 0.2, put on each of the game's actions in the input map for the triggers, and DIAGONAL, how wide in degrees each of a stick's diagonals is, 45 by default, both given to the options' reading of the sticks (`Options.Stick`, a `StickReading`), and the filter the picture is drawn through (`Filter`): the preset the settings choose (`PlayerSettings.Filter`), made once as it is chosen, and freed once another is. A preset that cannot be used leaves the picture unfiltered, its reason logged and kept (`FilterFailure`) for the options menu to say. One whose filter was drawn as the rendering context was lost (`ContextLost`) is kept in the player's folder (`UndrawablePresets`, `undrawable-filters.txt`, a preset's place a line) and is not made again on that device: the Retroid Pocket Classic's GPU drops its context drawing the heaviest RetroArch upscalers (#4934). While the mode in control is shown on a tube of old (`IShownOnCrt`), the opening's words and pictures (#4546), it is drawn through the tube's filter (`CrtFilter`) in place of the player's, made for it and freed once nothing is shown on it. | Change anything of play itself. |
| `CrtFilter`, `IShownOnCrt` | `game/filters/` | The game's picture as a television's tube of old shows it (#4546): each of the game's lines a beam across the window's pixels, brightest along its middle and wider where brighter; soft across from one pixel to the next; the tube's red, green and blue stripes where a pixel is wide enough; a faint glow about what is bright; the glass bowed a little and its corners darker. A mode says whether it is shown on it now (`IShownOnCrt.ShownOnCrt`): the opening, from once the card's lines are gone until its last page has faded out. It says too what is reflected on the tube's glass (`IShownOnCrt.Reflection`, a `GlassReflection`: a picture, where it lies in the game's picture and how strongly), which the tube lays over all it shows, flat at its place, adding its light as a reflection does: the opening's Samus, her portrait and eye drawn in a picture of their own, over the terminal she types at, as strongly as the pages show through their crossfades and as the fade and the screen's darkness over them leave her (`ScreenFade.Covering`, `ScreenDarkness.Covering`, #4679). | Be a player's preset; show anything but what a mode asks it for. |
| `RetroArchFilter`, `RetroArchPreset`, `RetroArchShader`, `FilterPresets`, `UndrawablePresets`, `ShaderImport`, `GlslPreprocessor`, `GlslParser`, `GlslChecker`, `GodotShaderWriter` | `game/filters/` | Drawing the game's picture through a RetroArch shader preset (#4288), as RetroArch would draw a console's: the presets of the shader packs installed as mods (#4860), in either of RetroArch's formats (`.glslp`, `.slangp`), each in a mod's `filters` folder or any folder within it with the shaders and pictures it names (`FilterPresets`, through the library's `FilesWithin` and `FileOf`); none are bundled. A pack's zip as RetroArch's makers give it, presets and no manifest, imported on the MODS page is made into a mod of its own (`ShaderImport`, #4884): the pack laid whole in the mod's `filters` folder, a zip of one folder as it is and any other in a folder named for the zip, the mod named for the pack (`InstalledMods.MadeManifest`). So is a single shader file imported, a `.slang` or a `.glsl` (#4885), laid in the `filters` folder with a preset of one pass beside it that names it, as RetroArch makes of a shader file loaded by itself. A preset is read as RetroArch reads one (`RetroArchPreset`: the presets it references first, its own settings over them, paths from the file that names them, its comments, numbers read as far as they go); each shader is read and checked as GLSL (`RetroArchShader`: a `.glsl` as GLSL ES 3, its two stages by `VERTEX` and `FRAGMENT`; a `.slang` split at its stages; `GlslPreprocessor`, `GlslParser`, `GlslChecker`), and written again as Godot's own canvas shader (`GodotShaderWriter`), with only the uniforms it reads, GLSL's own conversions written out, arrays of arrays held as one array, matrices of fewer rows held in a square, each function written again for each way its samplers are read, an assignment within an expression written as a statement before it, and a choice (`?:`) standing as a statement that assigns in its branches as an `if` (#4725), the integer bit functions GLSL has and Godot's compatibility renderer has not written as functions of the shader's own (#4731), an array sized after its type counted from what it starts as (#4733), and a pass whose colour is a `uint` (RetroArch's `R32_UINT`) drawn as its four bytes, read back exactly by a `usampler2D` written as a `sampler2D` (#4735), and an array of structures started from a list in braces where it is declared, the only place Godot makes one (#4726); a `#pragma parameter` is read as RetroArch reads it, its numbers after any spaces or none (#4727); a preset is read as RetroArch's config reader reads it, a value that begins with no number nought (#4730) and a line with no `=` passed over (#4734). `RetroArchFilter` draws the passes, each into its own picture at the size the preset says, the last onto the window, and gives each what RetroArch would: its source, the original, earlier passes and their aliases, a pass's own last picture, earlier originals, the preset's pictures and parameters (a sampler only ever a picture, though a parameter have its name, #4732), the sizes, the frame count (the game's updates since it started, which a preset chosen later does not restart, #4729) and its direction, a GLSL pass drawn onto the window its position and `gl_FragCoord` counted up from the bottom as RetroArch's GL driver draws its last pass (#4728), and to a GLSL sampler of a name of its own (Cg's `decal`) its source, which unit 0 holds in RetroArch (#4721); it draws no HDR. What a shader needs that Godot's compatibility renderer has not, it refuses, saying where. | Change anything of the game's own picture or of play. |
| `MusicPackImport` | `game/musicpacks/` | An MSU-1 music pack as players download it made into a mod of its own on the MODS page's IMPORT (#4873): a zip, or a folder of which one track is chosen, its tracks told by the numbers their names end in and laid under the names of the pieces DarkShock's MSU-1 hack plays each for. | Say whether a piece loops, or play a track (`Msu1Track`, `ContentLibrary`). |
| `PauseScreen` | `game/pause/` | The whole of a pause: the screen darkening over play that goes on (it steps the playing mode itself, without the pause action, and gives way to whatever play hands over to, but for a door or the time up begun on the last update of the darkening or of the brightening, which go on as the cartridge's do), every sound stopping, the pause screen brightening, in use and darkening, and the screen brightening over play again; a level of darkness at a time, with one black update each way. The HUD stays over it. The map page shows the area's map through the opening of the page's frame, with the arrows of the ways it can be moved and the sign of where Samus is; the equipment page switches equipment through the player's `Inventory` (the selector moves first, so a press on the update it moves switches what it moved onto), and her reserves, once started pouring, pour until she is full or they are empty and are left empty. Turning the page (angle up from the map, angle down back) and leaving (pause) answer to an action only once what is held has stayed the same a while. The map moves as VARIA's smooth map controls move it, in eight directions, gathering and losing speed (`ScrollingMap.StepScroll`), and the cartridge's A switches it, through a turn of the page, to the map of the next area explored, without the sign of where Samus is on another area's map; where play is held to the cartridge's that switch is set aside (#3032). Its backdrop, buttons, fades, the pictures of each thing switched on and off, the selector's looks and places, her suit's outline, her reserves and its sounds all come from `pause/pause.json`, as do the pieces the options page is drawn with as one of its pages (`options_page`, #4692), which the extractor cuts from its backdrop's frame and grid, the equipment page's SUIT box, its labels, the reserves' mode and bar, and its selector. | Hold inventory state. |
| `ChoiceList` | `engine/ui/` | A list of lines with one marked: up and down move the mark, and confirm and cancel are reported to whoever steps it. The lines not chosen may be tinted (`UnchosenTint`), for a font with no mark to write before the chosen one. | Hold words or act on a choice.  |
| `ModsMode`, `ModRepository`, `NuGetVersion`, `VersionRange`, `GitHub` | `game/menus/` | The page of mods (#4860), MODS on the title's own menu, a mod manager: INSTALLED (the mods installed in the player's order, each ON or OFF; a mod's rows, to switch it, to switch each of its options (#4859), what each does said beneath while the cursor is on it, to move it, update it and uninstall it), BROWSE (every mod the repositories offer the running game, the project's repository always among them and the player's added; a mod's rows, INSTALL, UPDATE and UNINSTALL), SEARCH (the mods offered whose words or tags hold what is typed in `OptionsMenuLook.Entry`, and TAG, those with one tag of the mods offered; none until either is given), REPOSITORIES (to add and remove the player's), and IMPORT (a mod's zip made for the running game, a zip with no manifest (`InstalledMods.HoldsManifest`) made into a shader pack's mod by `ShaderImport`, a single shader file made into a mod by it too, or a SpriteSomething sheet made into a sprite set's mod by `SamusSpriteImport`). A mod's page, installed or offered, has its rows alone: DETAILS, its details on a page of their own a page at a time (MORE), its version and maker, game versions, repository, that it changes play, tags and description, and PREVIEWS, its preview pictures one at a time over the whole screen at the most whole multiple of their size that fits, the next and the one before by a press, a tap or a swipe; a mod offered's previews are downloaded as they are asked for (`ModRepository.Previews`), each checked against its git hash. Work is done apart from the page, which says what came of it and, where it failed, why, leaving what was installed as it was; whatever changes the mods lays them again at once (`ShownSettings.Apply`). `ModRepository` reads a repository's `Mods` folder: its version manifest, each mod at its newest version made for the running game by the NuGet range it gives (`NuGetVersion`, `VersionRange`), with its options, described as its `mod.json` is written (`Described`), and each file downloaded at the commit read, checked against the git hash GitHub gives of it. `GitHub` asks GitHub through Godot's own HTTP and TLS, a frame at a time, following a redirect (the release check's and the mods' requests). | Write to the mods by any other route, or download what the player did not ask for. |
| Menus | `game/menus/` | Title (`TitleMode`), file select (`FileSelectMode`; its IMPORT, on EXIT's row, takes a saved game from a cartridge's kept memory, an emulator's .srm or .sav, into one of the game's: the system's file chooser, then a page of FILE, FROM, TO, IMPORT and BACK in the options' look, asking again before it replaces a game (`ImportSaveMode`), the saved game read by `CartridgeSave` in `game/saves/`, which the movie runner reads by too, #4944), the cartridge's options (`OptionsMode`, stopped at after a file is chosen only where play is held to the cartridge's; otherwise the game chosen starts at once, `GameLoad.OfChosen`, #4460), game over (`GameOverMode`), and how play is come into: the load (`GameLoad`) and the arrival (`Arrival`). Choosing a file changes no setting: the settings are the player's, one set shared by every game (#4647). A death the screen is already black for, as Ceres blowing up with Samus aboard and time running out on Zebes end, ends on one update of its own (`DeathBlackOut`) on which the update's random number is drawn and nothing else is done, and the game over screen opens on the next. `GameLoad` is the one update a game is loaded on: the update's random number is drawn, then the game is set up (the save slot's, a new game, play going on at the landing after Ceres, or the Spacetime Beam's warp or reset) and play is made with its room, laid under an `Arrival`; a new game's arrival saves the game to the session's slot as it is made, its room and player set up, to resume in the game's first room at its first entry point. A saved game taken up from its map is one Samus appears in: the load says so to the sound flow (`CartridgeSounds.SavedGameAppears`), and the room's entering then asks for its set, her fanfare after fourteen turns of the music's queue and the room's music or silence after 365 more, in place of the room's music. The `Arrival` holds the screen black for the load's waits (67 updates; 76 for the landing), on which no number is drawn and neither the music nor the sounds get a turn, then plays play beneath itself for thirty updates while the screen comes up a level every other update, on terms that let nothing follow (no death, no refill, no pause, no take-over), and hands back to play. Each is a `GameMode`; their words come from `GameText`. The game starts on the title, and the game over screen is what follows a death. The title begun afresh, as the game starts or as a game is left for it, forgets the last game (`GameSession.BeginAgain`). The title reads its opening (cards of typed words, moves across its backdrop, the backdrop drawing back, the title and the copyright fading in), its backdrop, the larva on it, its pictures at rest and its sets of demos from `menus/title.json`; a press cuts the opening short, and a demo comes back to the title at rest; at rest it offers PLAY (the file select), OPTIONS (the options menu) and QUIT (out of the game), in the options menu's look (`MenuRows`), except where play is held to the cartridge's, where a press goes to the file select as on the cartridge (#4461); `DemoSchedule`, a session service, keeps which set is due. `ReleaseCheck`, a session service, asks GitHub once as the game starts for a full release (`vX.Y.Z` alone) newer than the version the build carries (`application/config/version`, stamped by a release's `tools/release.py stamp-version`; a build with none asks nothing); once one is known the title offers UPDATE above QUIT, which opens its page in the web browser. A failure to ask is written to the log alone (#4586). It asks through Godot's `HttpClient`, worked on as each of the tree's frames is drawn, never .NET's: the Android game's .NET TLS loads OpenSSL's libssl, which Android gives no app, and aborts the game without it (#4794). A demo (`AttractDemoMode`) starts Samus at a place in a room with what its file gives her, and as its file says: standing, facing forward as her ship leaves her, rolling, falling, or already flying a shinespark (`ShinesparkState.Launched`); the place is her middle in that body. It also says where the view is as it begins (`RoomEntry.ViewAt`), which the room then puts there in place of about her. The game over screen reads its page, the crying larva and the cursor from `menus/game_over.json`. File select reads its pages, what it lays over them for each saved game (a game on Hard marked HARD under its time, in the menus' lettering), its helmets, cursor and copy arrow from `menus/file_select.json`; a saved game chosen there starts (`GameLoad.OfChosen`), or, where play is held to the cartridge's, goes on to the options. A new game opens on its page of difficulties (`DifficultyMode`, NORMAL and HARD, in the look of the options menu) before its opening, which records Hard as a fact of the game as it is made (`GameLoad.OfNewGame`); under TAS SYNC it opens on the opening, on Normal. The options read their pages, what is laid over them for the language and each toggle, their headings and cursor from `menus/options.json`; their first row starts the game, and, where play is held to the cartridge's, their page of buttons lists each action with its button in the game's font (otherwise the buttons are set on the options menu's Mapping page, and the first page is drawn without their row). A saved game shows where it was saved before it starts (`SaveMapMode`, from `menus/save_map.json`, when the game was saved at a place that file marks): black for a moment, then the planet opening from the middle of the screen with every area the game has been saved in named and the one it was saved in lit; confirm opens a window from that area's name onto the area's own map as that screen colours it (`menus/save_map/areas/`), with the place saved at pulsing, the stations found, the ship and the bosses; the directions move it, confirm there fades out and starts the game, cancel closes the window back to the planet, and cancel on the planet goes back to the file select, or to the options where play is held to the cartridge's. `ScrollingMap` (`game/pause/`) is an area's map laid behind a frame and moved, which that screen and the pause screen's map page both use. | Touch a running session.  |
| `AudioDirector`, `ISoundOutput`, `SoundPlayers`, `MixedSoundOutput`, `StereoPan` | `engine/audio/` | Playing the music a room or event asks for and the sounds the session's `ISoundFlow` has started, each on its channel; a sound of several layers that loop apart is one stream of them together (`ContentLibrary.LoadSound`). Where they play is the director's output: Godot's players to the sound card (`SoundPlayers`), or, for a recording, its own mix of them, an update's worth at a time at 48 kHz (`MixedSoundOutput`). The music and the sounds each play at their own volume, which the director takes from the game's definition every update (`GameDefinition.Volumes`; this game's are the player's BGM and SFX settings, its music and its sound effects), so a change is heard at once on every screen. Where the definition says sounds are heard by place (`GameDefinition.PlacesSounds`; this game's STEREO, on the audio page, on by default), the director pans each channel every update toward what its sound was asked for from, by where that stands across the part of the room on the display (`ShownView.RectOf`): its middle as the sound is, its edge and past it all the way to that side, as Godot's 2D players pan at full strength; it is followed while it stays in the room the sound was asked for in, and once that room is left the channel stays where it was last heard. A sound of no one place, and every channel without stereo, is heard as it is. The players pan each channel on a bus of its own (an `AudioEffectPanner`, sent to the master bus), made with the channel, named for the output and removed as the director is freed; a recording's mix pans each channel by the panner's own arithmetic (`StereoPan`). A piece of music may carry sound effects (`ISoundFlow.MusicSoundEffects`): they are a sound of their own, played with the music on a player of their own, started and stopped with it, at the sounds' volume, and stopping the channels leaves them (#4743). | Affect gameplay by its timing. |
| `InputSampler` | `engine/input/` | Producing one `GameInput` of actions, and of the devices' buttons pressed, per update from the player's devices and bindings, or from a recorded demo. The game started with `--record` (or `--record=<file>`) has the loop write the session to a file as it is played (`InputRecording`): the player's files it starts from (every data file of the player's folder and every save), each update's actions held and buttons pressed, the picture's size as it changes, and each room the player comes into and by what, in JSON lines written by a thread of their own. Started with `--play=<file>`, the game plays a recording (`InputPlayback`, the input source in place of the devices): from the player's files it started from, put in a folder of their own that the game keeps its files in meanwhile (`PlayerFiles.PlayFrom`), with each update's input and the picture's size as recorded. A recording writes what of the pointer changed in an update with its actions: where it moved to, a press, going back, the wheel's steps (#4627). | Let anything else read devices. |
| `InstalledMods`, `InstalledMod`, `InstalledOption` | `engine/content/` | The mods installed in the player's files (#4860): each a folder of files laid out as the assets tree is, with its manifest (`mod.json`, `ModManifestData`), unpacked from a zip or downloaded from a repository, and the list of them in the player's order with each switched on or off, and each of its options as the player switched it, with the repositories the player added (`installed.json`, `InstalledModsData`). A mod's options (#4859, `ModOptionData`) are parts of it the player switches on its own, each on or off as its manifest has it until switched (`SwitchOption`), its files in the mod's `options/<id>/`; a mod whose options are not its folders there is refused. A mod's tags (`Tags`) are words given once each, and its previews (`Previews`) PNGs in it no larger than the standard screen (`PreviewSizeOf`), shown as they are or enlarged a whole number of times, never shrunk; a mod with one missing or wrong is refused. Installing fills a folder beside them first and then puts it in place of one of its id, keeping that one's place, switch and the switches of the options it still has, so an archive that cannot be installed changes nothing; a name in an archive that leads outside the mod is refused. It gives the folders to lay over the assets (`Layers`): of each mod on, its options on, the first over the rest, over its own files, leaving out each part, its own files or an option's, that changes play while play is held to the game's own. `None` is no mods, for checks, recordings and captures. | Lay its folders itself, or be written to by anything but the MODS page. |
| `JsonLayers` | `core/Rebirth.Core/Json/` | One JSON document of several laid over each other (#4860), key by key through every object: a key a layer leaves out is the next layer's, a key given as `null` is null, an array or any other value is taken whole from the first layer that has it, written as it was read. | Know what a document holds. |
| `ContentLibrary`, `PictureNames`, `PictureTurn` | `engine/content/` | Loading art, audio, layouts and data files, by their path in the assets tree and the mods laid over it (`LayOver`, #4860: a file from the first mod that holds it, a data file's values key by key through `JsonLayers`, a folder's data names and files from all of them), and the project's scenes by theirs (`LoadScene`). A picture's path is its name: each picture is stored once with every flip and rotation of it, in a file named by an id of what it shows, and the tree's one list of the pictures' names (`pictures.json`, `PictureNames`), each with its file's id and the turn that makes what it shows from the file (`PictureTurn`), is read whole as a library is made, and kept for every library of the tree, so a name becomes its file and its turn without a look at the disk, the file is read turned so, and names that show the same pixels the same way round load one texture (#4749). A picture is loaded once and kept while it is used: as play changes rooms (`PlayingMode.ChangeRoom`) the library lets go of each picture that nothing draws and that the room left did not ask for (`LetGoOfUnusedPictures`), and the room left, gone, is collected then, so a long session does not gather every picture it has shown on the graphics card until a device runs out of room for them (#4103); what is worked out once for each picture is kept in a `PerPicture` table, which holds its pictures weakly and lets an entry go with its picture. A scene is loaded once and kept for the whole process, whatever libraries come and go in it: everything made from a scene named by its path (a room, a shot's projectile, a weapon's) is made through it, and nothing loads a scene by path for itself, because a scene let go is found again by Godot's loader while it exists, and one found after the collector took its managed half and before its finalizer ran is an error for the scene and ends the process for a scripted resource it carries (a room's `RoomVersion`s and `Condition`s). A resource file whose root is itself scripted, as the game definition is, is loaded once by whoever loads it and kept as long as it may be loaded again: the checks keep the game definition for their whole process (`ProjectDefinition`). It knows each picture's twins, the pictures with the same pixels (`TwinsOf`, which `pictures.json` tells: the names that show one stored file), and a picture's map of regions, a picture beside it by its name (`.regions.png`). | Read the ROM or reference the extractor. |
| `AssetsMaker` (base) | `engine/content/` | How a game's assets are made from a file the player supplies: the setup's words, in the player's language or the device's (`Words`, under the names `SetupWords` gives, #4834), among them what the player is asked for; its version (assets made under another are made again), and the making itself, into the installed folder, all of them or none, telling how far it has come (`MakingProgress`: the step, how much is done, and a count that moves with the work). Every `GameDefinition` gives one. | Show anything, or choose the file. |
| `ChosenFile` | `engine/content/` | A file the player chose in the system's chooser, read as it is asked for and never held whole, by its path or, where the chooser gives an address only Godot can open (Android's), through Godot. | Open the chooser, or know what the file is. |
| `GodotValuesLetGo` | `engine/core/` | Letting go, in Godot while Godot still stands, of Godot's values the program has dropped (arrays, dictionaries, names, paths): kept from the first game loop started (`GameLoop.Start`), it is let go of as Godot shuts down, with Godot's other objects still held and before the values still held are, and has every dropped value found and finished first. Godot leaves a dropped value to the runtime's finalizer thread, which can run after Godot has gone and crashes the program on its way out (an array of a node's children, dropped, ended capture runs that way). | Hold or let go of any value itself. |
| `AssetsSetup` | `engine/core/` | The start of an exported game whose assets are missing or another version's: opening the system's own file chooser at once for the file the first time (any button opens it again if the player leaves it without one), having the `InstalledAssets` keep it and make them off the main thread, showing the progress as a bar, the step and its count, and then letting the `GameLoop` begin the game. A failure is logged in full and said on the screen, and the player may choose again. | Know what the file is or how assets are made from it. |
| `ShaderSetup` | `engine/core/` | The start of a game whose shaders are not compiled for this computer as they are now (their version, which the build writes in with them, Godot's, the renderer, the graphics card or its driver changed, `IsNeeded`): drawing every shader the game uses once, out of sight, one to a frame, in each of the ways Godot draws it, showing the progress as a bar under the game's words (`shaders_preparing`), keeping what they were drawn for beside Godot's compiled shaders, and then letting the `GameLoop` begin the game. Which shaders it draws, and their version, the source generator `core/Rebirth.Shaders.Generator` writes into it (architecture guide, "Shaders before play"). | Compile a shader in play, read a mod's shaders, or run inside the session's updates. |
| `ShaderCrash`, `ShaderCrashScreen`, `LastExit` | `engine/core/` | A start that ended while it drew a shader before play, as a crash of the graphics driver ends it (#4970): the facts of the shader being drawn, kept in a file before each is (`ShaderCrash`: its step, the types it comes from, the versions, the graphics card, its driver and the device) and taken away once none is being drawn, the game is closed or the system puts it behind others; the screen the next start begins with, which shows them for the player to picture and send, writes them to the log, and goes on to draw the shaders again (`ShaderCrashScreen`, in the game's words `shader_crash...`); and why the system says the last run ended, with the signal and the calls of a native crash, which Android tells (`LastExit`). | Catch a crash, or skip a shader. |
| `InstalledAssets` | `engine/core/` | The assets installed in a folder as a game's `AssetsMaker` makes them: whether they have to be made (none there, or another version's), the file they are made from, kept beside the folder (`.source`), and the making, which notes the version made (`.made`) once it is done and does not keep a file the maker could not make them from. The setup screen and the launcher's setup step both go through it. | Show anything, or choose the file. |
| `FrameTimes`, `FrameTime`, `FrameSummary`, `NothingPressed`, `DiagnosticHost`, `DiagnosticWords`, `StatusScreen` | `engine/core/`, `engine/input/`, `engine/content/`, `engine/ui/` | A diagnostic run (#4907): the exported game started with `--diagnose` begins from the player's files as ever (their settings, renderer, saves and mods) but plays the definition's diagnostic game (`GameDefinition.CreateDiagnosticGame`) with nothing pressed: its input is `NothingPressed` in place of the devices, the picture passes no key or button on to what it holds, and the window's controls take none; and every frame drawn is timed (`FrameTime`: the mode and room, the updates played in it and their time, the processing after them, the CPU's drawing of every viewport and the GPU's as Godot measures them, the time from frame to frame, the garbage collector's pauses, the draw calls, the lights on). Once the run is over (`GameDefinition.HasDiagnosed`), or its window is closed, it writes into `diagnostics/` beside the game a CSV of every frame and a summary (the machine, graphics adapter and driver, renderer, display, the player's settings and mods; then `FrameSummary`: per place, in the order first come to, the frames, those late, the frame-to-frame time's mean, middle, 95th and 99th hundredths and worst, and each part's mean; then the slowest frames), prints the summary into Godot's log, shows it in the file manager, and the program ends. Each run writes into its own folder, named for when it began. A host's run (`--diagnose-hosted`, `DiagnosticHost`) is the Windows build's `SuperMetroidRebirthDiagnostic.exe` (`diagnostic/`), which runs as an administrator, starts the game beside it, and talks with it a line each over its standard input and output: the game shows on a `StatusScreen` (the assets' setup's words and bar, shared) that the CPU recording is starting and plays only once told `begin`; says `[diagnostic] played` and its folder once its play is over; and shows the host's steps, each in its `DiagnosticWords` (saving the recording, cutting it to the game's own thread switches, packing it, with how far), until `done` and the folder of parts, which it opens before ending, or `failed` and why, or the host going away, said on the screen until the window is closed. The host records with Windows' `wpr` (`CpuRecording`: CPU samples every 10 ms with their stacks, thread switches without, the process, thread and module records; its sampling interval put back after), cuts the recording to the switches in which a thread of the game takes part (`GameSwitchesFilter`, Windows' trace relogger through source-generated COM), tars the summary, the CSV and the recording, compresses the archive with ZPAQ's method 5 in blocks of 64 MiB, as many at once as the machine has cores and half its memory for (`Zpaq`, libzpaq linked in from `diagnostic/zpaq/`, built by its `build.cmd` with Visual Studio's C++ tools), and writes the stream into parts of at most 9,500,000 bytes (`PartsStream`, `.001` on): joined end to end they are a ZPAQ stream that `zpaq x` extracts. A diagnostic run never starts the game again for a renderer newly chosen: its host would lose it. | Change what is played, or time anything but a diagnostic run. |
| `AssetsPreparation` | `engine/core/` | RecompLauncher's setup step (#4672): the exported game started with `--prepare` makes its assets without a window from the file in `--source=`, or the one kept, printing the launcher's lines (`progress`, `progress 1 Already built`, `wrong-input game` and the reason, or a failure in full and its reason last), and ends with the exit code that says whether they are there. | Ask anything, or begin the game. |
| `WrongSourceException` | `engine/content/` | A maker's file is not one its assets can be made from, said for the player who chose it: the setup screen shows it, the setup step reports it as the launcher's wrong input. | Stand for any other failure of the making. |
| `PlayerFiles` | `engine/core/` | Where the player's own files are kept: with the game, each by `PathWithGame` (the saves, the mods and the options, in the game's own folder, so that it takes them along where it is moved or copied, #4791), or on the device, each by `PathOf` (recordings and the like, in Godot's user folder); all in the data folder RecompLauncher names in `RECOMPLAUNCHER_DATA` when it starts the game (#4669, #4971). Taking in what earlier versions kept on the device (`TakeIntoGame`). | Hold the game's assets, which lie beside the game (`ContentLibrary.InstalledFolder`). |
| `ExtractorAssets` (base) | `game/` | This game's assets as the asset extractor makes them from the player's ROM: what the player is asked for (a ROM, `.smc` or `.sfc`), and the extractor's counts turned into the bar's length (`Bar`). | Make anything itself. |
| `RomAssets` | `game/` | This game's `ExtractorAssets` in its Android build alone: it hands the ROM the player chose to the asset extractor, which the Android game carries, and takes its version from the extractor's own (`RebirthAssets.Version`: the identity of the code that makes the assets, its tokens alone, and of the data the extractor carries, so the same extractor gives the same version however and wherever it is built, and the assets are made again only when that code or data changes, #4566). It is the one place the game touches the extractor. | Exist in any other build, or use anything else of the extractor or the old code. |
| `ExtractorProgramAssets` | `game/` | This game's `ExtractorAssets` on a computer: it runs the extractor's program shipped beside the game (`SuperMetroidRebirthAssets`), asking it its version (`--version`) and having it make the assets from the ROM the player chose, reading its reports, a line of JSON each, for the bar. The program ends itself when the game goes away. | Carry or reference the extractor, or exist in the Android build. |
| `Recolouring`, `IRecoloured` | `engine/ui/` | Showing something drawn with some of its colours changed. A thing that can be recoloured (`ActorVisual`, `Terrain`, `Backdrop`) is told by whoever changes colours which colours to show as which (`ColourSwap`; the colour shown may be see-through, wholly or in part, which is how a thing fades in a colour at a time without changing where it stands: this game's Ridley shows himself so), under that one's own name (an `Enemy` shows its hurt flash so, in the colours its data gives for it under `hurt_colours`, and brighter only where its data gives none), so several may change different colours of the same pictures at once and each takes back only its own; where two change the same colour, the one that asked last is shown, as the last to write a colour of a palette is. A dark that covers a whole room, and what gives off light in it, is Godot's own lighting and no change of colours: a canvas modulate in the room and a light on each thing that gives off light, as this game's Fireflea rooms have (`FirefleaDarkness`). An enemy of several visuals that is seen through as a whole stands them in a group of its scene that draws them as one picture (`VisualGroup`, in `engine/actors/components/`, Godot's `CanvasGroup`), which `Enemy` looks in for its visuals. What is done to the whole picture is the group's: its opacity; its rows moved across, line of the screen by line (`VisualGroup.ShiftRows`), a row moved off the screen being gone from it; and its being shown in blocks of the screen (`VisualGroup.ShowInBlocks`), where every line of a block shows the row lying on the block's top line, each line moved by its own shift, and every pixel takes the colour at the left edge of its block. The group may also show the whole picture in one colour (`VisualGroup.ShowInOneColour`), as a flash of the whole thing, and add it to what lies behind it in place of laying it over (`VisualGroup.ShowAdded`), as something seen through that brightens what it lies over. This game's Phantoon fades so, his eye covering his body where it lies over it, wavers so as he appears, and is drawn out so as he dies, mouth, tentacles and body as one; his hurt flash is the whole of him shown white for two updates of every four, as the cartridge writes one set of colours for all of him; and he is seen through, added to his room, but while he swoops and in his turn in a flame rain, when he is solid. A change of colours is read from data by one reader (`ColourChange`: colours listed place by place, each thing shown those of the places it shows pictures from; `ColourChange.SwapsFrom` reads one place's). Something that changes colours in its own turn, or as the room is set up, shows the change itself, at once: on its own visuals (`ColourChange.ShowOn`, `Recolour`) and on the room's terrain and backdrops (`Room.Recolour`), so it is seen on the update it is made and through a door's passage; the room's terrain and backdrops are set up before anything enters the room, so what enters may change their colours as it does (Ridley's arena is hidden in black so, and comes out of the dark by his own count). The change is made by a shader where the pictures are drawn, which swaps exact colours: no picture is kept twice for it. A swap may hold in one region of a picture only, which the shader reads from the picture's map of regions; and each thing says which places it shows pictures from, so a change written for one place's pictures is shown only there. A thing drawn from one picture may also have its rows waved (`Recolouring.Wave`, a `RowWave`: from one of its rows on, each row reads the picture as many pixels further on, across or down, as a table gone round row by row says), as the cartridge moves a layer's lines one by one; an actor's pictures, which are drawn once and cannot read past their own edges, are waved and shown in blocks as the one picture they make together, by their group (`VisualGroup`), as this game's Phantoon is; a room's backdrops are waved so by the room's `BackdropWaveEffect` (`Backdrop.ShowWave`), a room effect that plays a wave's data file (a table of whole pixels gone round a row at a time, the updates each step shows for, whether rows are moved across or down, and whether only the rows below the room's liquid's surface are waved or every row in view), which this game's generator places where the cartridge's water has a background wave and where its lava or acid sways with the heat, a liquid in sight or not; and only a thing that is waved is drawn with that part of the shader. | Decide which colours change, or when. |
| `RedAsShown` | `engine/ui/` | The look of a glow that shines red as shown (#3999): a picture drawn again over itself, added on and unshaded, each pixel a colour effect changes now in the colour it is changed to, as strongly as that is red, and nothing else of it; a material made in it (`Made`) is shown each step's colours (`Show`). It is added at the strength that gives back what the world's dark takes (`Plain`), so a pixel in a flash shows in the flash's own colour as plainly as on the cartridge (#4283). Drawn by a `HeatGlow` and a `BackdropRedGlow` that glow red as shown: the escape's red flashes (#4283, #4284). | Affect play. |

**Assets.** Everything of this game that can live in an external file does. They come from the player's ROM, are
never committed and never shipped, and producing them is the asset extractor's job and no part of the Godot
project. (The Android game carries the extractor and calls it once, to make them on the device: `RomAssets`, and
the manifesto's section on what the owner has settled. The Windows game runs the extractor's program shipped
beside it: `ExtractorProgramAssets`.)

- The line: **behaviour and structure are in the project; values are in files.** The project holds code, each
  actor's scene (which nodes it is made of), and each room's scene (what is placed where). The files hold the art
  and sound, the tile layouts and their patches, and the numbers and words. If a thing could be either, it is a
  value in a file.
- Every asset is a plain file in a common format: text, PNG, Ogg Vorbis. No binary blobs, no engine-specific formats, no
  packed archives. Text files use names, not numbers standing for names, and are laid out to be edited by hand.
- The engine defines each format and documents it beside `ContentLibrary`. The asset extractor is one producer of
  those formats; a person with an editor is another.
- `godot/assets/` is where a developer drops the extractor's output. It is git-ignored. Godot imports it, so the
  assets are visible in the editor.
- The exported game does not contain `assets/`. It loads the same files from the folder the extractor installed
  them to.
- A scene or resource never holds a direct Godot reference to a file under `assets/`. It holds the file's path
  within the assets tree, on the component that shows or plays it.
- **Colours that change are changed by a shader.** A glow, a flicker, a flash or a fade that changes some colours
  of a picture and leaves its shapes is a list of colours each shown as another (`ColourSwap`), handed to what
  draws the picture (`IRecoloured`); its data names each colour as the picture has it and as it is shown, place
  by place, since two sets of pictures may have one colour and change it differently. Where one colour of a
  picture has to become two (the cartridge drew the two parts from different rows of its palette), the picture
  has a map of regions beside it (`name.regions.png`: greys, a region as far from white as its number), which
  `ContentLibrary.LoadTexture` draws the picture with and the shader reads, and the swap names the region. No
  picture is kept again in other colours for a change of colours.
- `ContentLibrary` is the one place that turns a path into a texture, a sound, a layout or values, and the one
  place that knows which build it is in: an editor build reads `res://assets/`; an exported build reads the
  installed folder.
- A missing, misspelt or wrong asset or value is an error naming the file and what is wrong, in the editor and in
  the game. Never a blank or a default.

**Values from files, one class for writer and reader.** A thing's values are a class of their own in the shared
core, `core/Rebirth.Core`: `GunshipValues` for the gunship, `EnemyValues` and a class deriving it for each enemy
that has values of its own. The extractor writes the thing's data file from that class; the thing reads the file
into a new one and holds it (`Values`). The owner's decision, 2026-12-09: "Data classes in Core" (#4793). An exit of
the world by its room and name (`ExitRef`) is the core's too (`Rebirth.Shared`), since the randomizer's library beside
it (`core/Rebirth.Randomizer`) names exits as the engine does.

- A node that holds values has one setting: the data file its values come from (`DataFile`). The values are not
  properties of the node and are not exported, so nothing from the ROM is saved into a scene. A room object or a
  cued shot of a kind that takes nothing from a file names none (an item, which reads its item type instead; a
  station; a hidden area; a boss encounter; Bomb Torizo's fragments): it keeps the values its kind's class starts
  with, and reads nothing.
- A kind with values of its own makes its own class (`NewValues`), and takes from it, once it is read, what it
  keeps in forms of its own (`ReadValues`).
- Every file the game reads or writes is such a class: a data file, the pictures' names, the options, a save. The
  class is marked `[JsonSerializable]` and is `partial`, and the source generator `core/Rebirth.Json.Generator`
  gives it `Serialize()` and `Deserialize(string)`, which write and read every settable property it and its
  serializable bases declare (`Rebirth.Json.JsonSerializableAttribute` lists the types a property may have).
- The JSON: names in snake case, or what `[JsonName]` gives one property; enums by their names; dictionaries as
  objects; written indented, a null left out. Reading, a missing value is an error unless its type is nullable,
  and a name the class does not have is an error unless the class is `[JsonTolerant]` (GitHub's answer to the
  release check). Files players already hold that were written in Pascal case keep it (`[JsonNaming]`: the save,
  the options and the tester's assists). Comments are allowed.
- This is one mechanism, used by every type that holds values. No type reads its own file its own way.

**Why, and extending it.** The community gets Super Metroid as files they can open and change, which is why
formats are plain and named. The extractor and the game are compiled against one class for each file, so a file
the extractor writes is one the game reads; a difference between them is an error when they are built, not when a
room loads. So when adding anything with numbers or words in it, make them properties of its values class in the
core and let the generated code fill them; never add a second way of loading data, never build a file's JSON by
hand, and never put a value in code. A value type that is not a primitive names its own converter
(`[JsonConverter]`, `IJsonConverter<T>`), as `Pixels` does. A property of any other kind of type goes to the owner
first: the owner's words, "if it needs _anything_ beyond that, you will stop and ask me about it". The UI
types split the same way as everything else: the engine has the parts any game's screens are made of, the game has
its particular screens. A new screen is the game's; a new part two screens share is the engine's.

## 9. Adding something

Each recipe is everything that changes. If a recipe seems to need more, the thing is in the wrong type; go back to
section 2. Whatever is added is written into this document in the same change.

- **An enemy:** a folder under `game/enemies/`; a scene; a class deriving `Enemy`; its states; its data file.
- **A boss:** the same under `game/bosses/`, and a `BossEncounter` placed in its room.
- **A projectile, pickup or effect:** settings on the base where they suffice; otherwise a scene and a class
  deriving the base.
- **A weapon, item, liquid, pickup or hit kind:** a data file or a name, listed in the `GameDefinition`.
- **A block:** a `BlockType` made from the block rules.
- **A fixture:** existing room object kinds placed together, with settings. A new kind only by section 5's note.
- **A room:** a scene under `game/rooms/<area>/`, and a `RoomSequence` beside it if it has one.
- **A Samus state:** a class deriving `State` in `game/samus/`, and a row in section 6.
- **A mechanic any game would want:** in the engine first, as a property, state, setting or component of the type
  it belongs to, switched on by the game.
- **A capability one thing asks of another:** an interface beside the type that asks.
- **A compatibility answer:** a small class in `game/compatibility/`, listed in the `GameDefinition`, supplying a
  place the engine offers. If the engine offers no such place, add the narrowest one first, with the plain
  behaviour as its default.

## 10. Where everything in the game goes

Every kind of thing the old code contains, placed. All of it is this game's: it lives under `game/`, built on the
engine types named. The old code's grouping is shown only so each thing can be found there.

### Enemies

One `Enemy` scene each unless noted. Names on one line are one scene with different data files.

- Crawlers (surface crawl): Zoomer, Orange Zoomer, Armored Zoomer, Zeela, Sova; Sciser; Zero; Yard; Owtch.
- Flyers: Waver; Skree; Metaree; Rio; Geruta; Holtz (the flames of these two's tails are an enemy of their own,
  `SwooperFlames`, placed right after their swooper with its data: they take their turn only within the window, by
  where the flames themselves last stood, and draw a random number each turn, under a frozen swooper too, where they
  are only unseen; no shot meets them and they touch nothing, but a power bomb's blast reaches and hurts them as any
  enemy, `IReachedByBlast`, holding their turns off for the hurt and setting them to act out of the window); Squeept
  (its flame is a room object of its own, `SqueeptFlame`, taking its turn among the enemies, never frozen itself); Mellow, Mella, Maridia Fly; Multiviola; Viola;
  Ripper, Jet Ripper, Grapple Ripper (the last can be latched onto); Fireflea; Choot; Kago; Atomic; Spark; Covern; Sbug.
- Hoppers and the rest: Sidehopper, Large Sidehopper, Tourian Sidehopper; Dessgeega, Large Dessgeega; Boyon; Puyo;
  Beetom; Powamp; Cacatac; Zoa; Skultera; Bull; Alcoon; Polyp; Fune; Namihe; Magdollite; Nuclear Waffle; Hibashi;
  Yapping Maw; Boulder; Oum; Mama Turtle, and her Baby Turtles, each linked to her; Evir; Dragon; Shaktool; Work Robot (the
  unpowered one is the same scene, switched off, with a data file of its own, `enemies/work_robot_unpowered.json`,
  holding only the poses it stands in, drawn in the look of its room; a powered one steps a glow of its own, a
  `ColourSteps` on its own visual, begun as it is set up).
- Pipe bugs: Zeb, Zebbo, Gamet, Geega. They go back into their pipes by themselves.
- Metroids: Metroid; Mochtroid; the giant Metroid of Tourian (`BabyMetroid`, with the Sidehopper it feeds on,
  `DeadSidehopper`); and the giant Metroid of Mother Brain's fight (`MotherBrainBaby`, which she makes). The two
  share this game's own flight (`GradualFlight`, in `game/compatibility/`), whose speed changes by the cartridge's
  seeking steps one at a time (`SeekingSteps`), as Ridley's does.
- The husks of Tourian are enemies, not scenery, because shots and bombs set them crumbling: `Corpse` (the Zoomers,
  Rippers and Skree, one scene with a data file each), `DeadSidehopper`, and `DeadTorizo` with its heap of sand.
- Ki-Hunters: green, yellow, red. Wings are part of the Ki-Hunter, shed ones too.
- Space Pirates: wall, walking, ninja. Three scenes, their colours data files. What Samus and her shots meet of
  one is the boxes of the picture it shows, as on the cartridge: the three share a class that takes a
  `ColliderPoses` pose with every step of their timelines, which places two or three hurtboxes for her shots
  and as many hitboxes for her touch: the cartridge meets a shot and a touch on different edges of a frame's box,
  a pixel apart, so each box is written once for each (`EngineEnemy.ShotRect`, `TouchRect`).
- Oum: met by the boxes of the picture it shows, as the pirates are (`EngineEnemy.PosedByFrame`), each pose saying
  what each part does with a shot (its shell swallows one, its soft part answers by its reactions) and with Samus's
  touch (its jet hurts and shoves her, any other part only shoves her); its body and solid stay one square.
- Kzan: one enemy; its top and bottom are parts.
- Rinka: an enemy; its source is a `RinkaSpawner`, a `Spawner` that shares its places with the others in the room.
  One a source made is not put out when killed: it hides with its puff and gives up its source's place, its hurt
  holds it still as any enemy's does (a death that plays out, `DiesAtOnce`), and after a short wait it forms again
  at that place (`RinkaSpawner.HoldPlaceAgain`), as the cartridge's waits out its respawn delay.
- Zebetite (one node that stands again as each barrier in turn; a pair's lower stub is a Zebetite of its own,
  which the standing one makes on its first turn and which shares its health); Draygon's wall cannons; the eye of an eye door
  (`EyeDoorEye`, with the growth around its door as two visuals and its spit a `Projectile` of its own): an enemy
  each. An eye door's cap is a `Barrier` held shut by "the eye placed here is gone", and the eye is placed only
  while its destroyed fact is not recorded.
- Mini-bosses and bosses, each one scene: Bomb Torizo, Golden Torizo (one scene, two data files; its colourings,
  the golden one's by its health, the white of its own hurt flash, which stands in for every enemy's, and its belly's
  glow are changes of the colours of its pictures, and it works out each update its fade from one colouring to
  another and the glow's steps laid over them and fading with them, by `CartridgeColours`); Spore Spawn
  (the pieces of its shell and its core are hurtboxes that its timelines' "pose" cues move to where each frame has
  them, a shot meeting the first of them in the scene's order; how hurt it is and each step of its hardening are
  changes of its pictures' colours, its stalk's with them; the places its spores come from are visuals whose own timeline lets
  each spore go; its ceiling crumbles through a list of patches before the one that opens it; and the view is kept
  above a `ViewFloor` at the top of its chamber, which it releases as it dies); its spore (a `Projectile` that, shot, bursts
  where it is and leaves its drop as the burst ends);
  Fake Kraid; Kraid (its head, arm and foot are visuals of the one enemy; where shots meet its mouth, head and the
  ledges of its body, and where its arm touches, are `ColliderPoses` taken as its head and arm change picture; how
  hurt it is, the flash of a hit in the mouth and its dying are changes of the colours of its one set of pictures,
  which its spikes and nails show with its arm and foot, and its eyes' own colours are shown over them; what it does
  to its room, the ceiling it breaks, the platforms and spikes that crumble, are `PatchSequence`s; its room's fades,
  into its colours as it grows, to black as it dies and back once it has sunk, are lists of changes of the room's
  colours (`Room.Recolour`), one for each of a fade's own steps, which the extractor blends between the two colourings
  as the cartridge does and it shows as the shared fade count lets it step; the three spikes of its belly and
  its two nails are enemies of their own the room places, there until it is beaten; its rocks are `Projectile`s; the
  screens it keeps the view from until it has grown are `CameraZone`s it opens; its body is never solid to Samus;
  a room where it has been beaten places the same scene as what is left of it (`Sunk`), never seen, which takes
  its sinking's last steps over each time the room is entered, the wait, the steps of the shared fade count and
  its victory's music asked for, so that a door's fade in there lasts the longer); Crocomire
  (its tongue is a visual; the pieces of it a shot or Samus meets are ten hurtboxes its `ColliderPoses` place for
  each picture, each pose saying what every piece does and how far its mouth is open; what it does in the acid is a
  script in its data; the bridge's blocks, the walls that hold Samus in while it dies and the opened spike wall are
  patches; the pieces of the spike wall are a `Projectile` of their own class, the bridge's pieces and its fire
  plain ones; the screens of its room its fight and death shut and open it writes to the room's scroll cells
  itself; a room where it has been beaten places the same scene as its skeleton); Phantoon (eye, tentacles, mouth are parts, and so is the one pixel at its middle, a hurtbox that alone takes and spends shots on the update between its eye beginning to track and opening to harm; while its fight lasts the door of its room is wall, a patch of the room's terrain, and the door's cap is out of sight); Botwoon
  (its head is the enemy, sized by a cue for the way it points, and the thirteen segments of its body are shots
  of its own (`BotwoonSegment`) that stop hers and are not hurt; how hurt it is is a set of its pictures; its wall falls as a
  `PatchSequence` the room goes on playing after it is gone, and the `CameraZone` its wall kept shut is opened as
  the wall begins to fall); Draygon (eye, tail, arms are parts; its body's pictures are kept once for each band of its health; its data, not
  its cannons, says which cannon fires on which of its turns and from where, and each cannon in the room says which
  it is);
  Ridley and Ceres Ridley (one scene, two setups: one enemy written across three files, what both fights share and
  a file for each fight, chosen by its `OnCeres` setting; breakup pieces are `Effect`s; it has one set of pictures,
  and the colours it is in, the dark it waits in, each step of its eyes' and body's showing and each look of its
  health, are changes of their colours shown on all its visuals at once, each written with its arrival's colours
  and the rest laid together; its data says which parts of it can be touched and shot in each pose); Mother Brain (her brain, the joints of her neck
  and her beam are parts of one enemy written across several files, one per part of her fight; her glass and her
  turrets are enemies; her rings, bombs, drool and the glow at her hand are `Projectile`s of their own).
- What a boss does to the room (the camera's limits, doors, lights, the alarm and its countdown) is not in the
  boss. It tells the things listed on it (`ToldOf...`, `ToldWhen...`) a word, and a room object or the room's
  sequence acts on it; a change to the tile grid is a named terrain patch.

### Room objects

- `Barrier`: blue, red, green, yellow, grey and eye door caps, in every facing; the Ceres doors (they open by
  themselves while Samus is near, and the one to Ridley's room shows itself shutting as she comes in and is held
  shut until he has gone); the downward
  gate, opened by its switch, which is the game's `Gate` (`game/objects/gate/`), a barrier that holds one of the
  room's places for what its enemies launch while its column stands, as the cartridge's column is one of its
  enemies' shots: shut as the room is set up it takes one, opening it gives it back once its column has risen out of
  sight, and shutting it takes one as its column starts down, holding none where none is free; the shell around a
  statue-held item. The walls that fall are patches of the terrain: the old Tourian escape wall's put in place by a
  node of its room (`EscapeShaftWall`), the one the animals break by a `Relay`, Botwoon's by a `PatchSequence`. Mother
  Brain's glass turned out to be an enemy (missiles that reach her count against it), the tubes of her room
  projectiles (`MotherBrainCeilingPipe`) that fall as terrain patches
  clear where they stood, and her escape gate a terrain patch with thrown pieces as `Effect`s.
- `RoomExit`: every way out, each a `Door` of this game's.
- `Elevator` (this game's, `game/objects/elevator/`): every elevator.
- The two Chozo statues that come to life are one enemy
  scene (`ChozoStatue`) with two setups: the one walks through terrain by its timeline's strides with
  Samus in its hand, and the other lowers the room's liquid.
- The game has no platform that is not an enemy, and the engine has no such kind. The Tripper is an enemy (it can
  be frozen and shot), and the suspensor platform is the
  Tripper's scene with its own data, because it sinks under Samus's weight the same way. The shutters are
  enemies too, because shots set some of them off and destroy others: `Shutter` (the shootable shutter, the Kamer
  and the destroyable shutter, one scene whose settings say what sets it moving, how far and whether it comes
  back) and `GrowingShutter`.
- `Station`: save, energy refill, missile refill, map.
- `Item`: every upgrade and expansion.
- `GlassTube` (this game's, `game/objects/glass_tube/`): the Maridia glass tube. It is not a barrier: a power
  bomb only arms it, and it bursts when Samus next acts, holding her while it does. The shards and bubbles it bursts
  into are its own, not effects: visuals it moves, sways and flickers each update by their timelines' cues, drawing
  the room's random numbers as the cartridge's pieces do, and it stays in the room until the last of them is gone.
- `CeresElevatorDoor` (this game's, `game/objects/ceres_elevator_door/`): the blocked way to Ceres's elevator,
  blown apart once the self-destruct has begun; it also keeps the shaft's platform and glow flickering. The glow is
  the steps of a change of colours its data gives ("glow"), each held eight updates, shown on the room's terrain and
  on the floor with its parts while it is whole and again once it is gone.
- `Gunship`: the ship, as one object (`game/objects/gunship/`). Samus aboard it is in her state of facing forward and being put where something puts her.
  It is told to "land" by the landing's room sequence and tells what is listed on it when it has left the planet.
- `BossEncounter`: one per boss room. The Metroid rooms whose doors open when the room is cleared need none; their
  barriers are held shut by "this room has no live enemies".
- `Spawner`: Rinka sources. The pipe bugs are enemies that go back into their pipes by themselves.
- `Hazard`: Ceres steam (its reach follows its plume by its timeline's cues, and each vent waits a different,
  chance length before it first blows). The plants that seize Samus are not hazards: they are blocks of the
  room that a sequence of its own plays (`SamusEaters`).
- `Creature`: the Etecoons and the Dachora, during play (`Etecoon`, `Dachora`) and during the escape
  (`EscapeEtecoon`, `EscapeDachora`), in `game/objects/etecoon/` and `game/objects/dachora/`. The Dachora's
  glows, of speed and of the shine, are frames of changes of its pictures' colours, which its data lists
  (`glow_colours`). The echoes it leaves as it shoots up are visuals of its own, not effects of the room: the
  visuals under its node `Echoes`, one for each place in its trail, each left where it stood in the first place
  whose echo is gone, lasting and spaced as its data says (`echo_updates`, `echo_spacing`), shown on the updates
  of one parity of the short count by turns, and all playing its shinespark's timeline from its launch. The trapped Etecoons of the escape stand in nobody's way.
- The Tourian entrance statue is a plain node holding the pictures its hall's sequence
  shows and moves. Bomb Torizo's hand (`BombTorizoHand`) and the morph ball eye
  (`MorphBallEye`, in `game/objects/morph_ball_eye/`) are room objects of their own, each with a state
  machine of its own; the eye is drawn in the look of its room (`MorphBallEye.Look`, as an enemy's look by the
  room). The face blocks and the corpses are enemies.

### Terrain

- `BlockType`s: shot, bomb, power bomb, super missile and speed blocks, regrowing or not; crumble blocks, regrowing
  or not, in each size; blocks hidden until shot, bombed or seen by X-ray; spikes; conveyors and treadmills; sand;
  grapple blocks, lasting and breaking.
- Patches: everything the old code's scripts wrote into the tile grid during play (a collapsing bridge, a boss's
  room changing, a wall opening).

### Room conditions

- `Liquid`: water, lava, acid, including the rising acid of the escape.
- `RoomEffect`: heat, rain, fog, spores and Ceres haze are the engine's `OverlayEffect`, each with a look (heat with
  ongoing damage as well); the earthquake is the engine's. An overlay is laid over the view by its room whenever
  the room shows itself (`OverlayEffect.Follow`), so it is there from the moment the room is seen, before the room's
  effects have had a turn; its pictures and its drift move on as it is stepped. The
  Fireflea rooms' dark is this game's own (`FirefleaDarkness`, in `game/effects/`), told to darken by each Fireflea
  that dies; it looks at the deaths as it is stepped, so a death shows from the update after. By the owner's wish,
  and beyond the cartridge, which darkens only what lies behind the room, the dark covers everything in the room
  that gives off no light: a canvas modulate takes it from everything drawn there, and each light placed in the room
  (a Fireflea's glow, a `PointLight2D` of its scene) is lit as strongly as the room is dark. The HUD is not darkened.
- `Backdrop`: room backgrounds, the scrolling sky (a backdrop is drawn behind everything else in its room); where a room's effect sets going an animation of blocks that changes blocks of the picture behind it, the backdrop steps through that picture's frames, as the screens of the Wrecked Ship's Attic and the lake behind Crateria's two ocean rooms do; the Ceres rotating floor and the tilting picture of its
  elevator shaft are `TurningFloor`s (a turning floor lies where its `LiesAt` says, level or turned: the shaft's lies
  a row above the room's own rows, where the cartridge shows a room's picture against what stands in it). A turning
  floor lays its picture in its `DrawPicture`, so what is drawn again over it (its emission map, its red glow) is laid
  and cut as it is. The shaft's platform she lands on, a part of the floor the elevator door flickers, glows beside it
  (`PlatformGlow`, a `SurfaceEmission`, #4377), as the arrival's pad does. What a level draws behind itself is one picture, with the part of it the
  cartridge draws in front of the room's things beside it: Ridley's room on Ceres is all that part, over tiles
  that are black all over. The floor he flies off over is put away until he flies, and while he does `CeresGetaway`
  gives it the depth in front of the room's tiles (`RoomDepth.BehindThings`), where the cartridge shows it in
  their place.
- `CameraZone` and `Trigger`: every scroll region and scroll change.
- Room versions: every case where the old code had more than one "state" of a room.

### Room sequences

A sequence is told "start", and one that knows other words acts on them. Each lives beside its room, under
`game/rooms/<area>/`; one that rooms of several areas use (`TypedWarning`, `EscapeRoom`) lives in `game/rooms/`.
`TypedWarning` types
a warning across the screen, from the update after it is started, and tells what is listed once the wait after its
last letter has passed; the words stay written. Mother Brain's room uses it. How a typed
warning is laid out and typed (its font, where its words begin, how long a letter takes, how many letters at the
start are followed at once, how many letters go to a sound, the sound of a letter, and the pictures of a second
wording, with the languages it is shown in and, for `TypedWarning`, how many updates of typing pass before it shows)
is a data file named for it under `text/typed/`.

Ceres: the colours its doors take once Ridley has gone (`CeresDoorColours`: given to a room's doors as the room is
set up, or to a door that stands open and unseen until it first looks about it the moment it first shows its own
picture, as a change of colours written by the extractor, so a door there while he left keeps its own until the room
is entered again); the elevator arrival (`CeresArrival`: the pad that sets Samus down); Ridley's getaway
(`CeresGetaway`: he flies off over the turning floor and throws Samus aside, then the self-destruct's warning comes
up, is typed out and stays up flashing, and the countdown begins); the station shaking once the self-destruct has
begun (`CeresShaking`, each shake felt heavy in the player's hands for as long as it lasts); the falling debris (`CeresDebris`); the elevator shaft tilting and the elevator taking Samus
(`CeresShaft`, which tells the `Escape` service she has left). Crateria: the gunship landing. Brinstar and
Norfair: the Dachora shaft camera (`DachoraShaftCamera`: while the shaft's top is open to the view, the view is moved
right over it a few pixels an update), Crocomire's room shaking (`CrocomireRoomShaking`: the terrain is shown shifted by as much as he
rattles his wall). Maridia: the transport tube ride (`TubeRide`: Samus held as she came in and moved by the room at a speed that gains). Tourian: the entrance
statue's hall (`TourianStatueHall`: the guardians' eyes, each one's release once its boss is beaten, and the
statue's descent, which is its part of an update's opening (`IOpeningStep`), played before the update's random
number is drawn; the statue is the room's backdrop, which the hall sinks, with a picture over it for each
guardian's eyes and for each turned grey (those of the guardians that are part of the backdrop's picture lie behind
the room's tiles with it, at `RoomDepth.BehindRoom`, and stand still against the display's corner as the backdrop
does, the camera's corner moved by a taller display's shift (`ShownView.CornerOf`), laid each frame; each effect a guardian lets out is cut in the colours of the
light of that guardian's eyes), and its floor crumbles away as a change to the terrain its data gives), and the rising acid, which is a `Trigger` telling the room's `Liquid` to rise. A watch on a
room (`RoomWatch`, in `game/rooms/`) records facts once its condition holds: each Metroid room cleared, and Zebes
waking when a room's guard is killed. Norfair also has the lava that chases Samus out with the Speed Booster
(`SpeedBoosterLavaquake`). Every room with lava has its bubbling (`LavaBubbling`, in `game/rooms/`): an opening step
(`IOpeningStep`) that counts the liquid's moves, the first only starting the count, and every 112th move while the
surface lies within the room asks for one of the three bubbling sounds, chosen by the number as it stood before lava
stirred it on that move, read and not drawn. Acid does not bubble. Kraid's room, once he is beaten, shows the colours his death's last fade ends on from the
moment it is set up (`KraidRoomColours`, in `game/rooms/brinstar/`: the last step of the "sunk" fade of his data, on
the room's pictures). The escape:
explosions and shaking in each escape room (`EscapeRoom`), each blast felt heavy in the player's hands for as long as it goes off. The plants of Brinstar that seize Samus (`SamusEaters`, in `game/rooms/brinstar/`): one in each Brinstar room finds the blocks of the terrain that are plants, by their block type, and plays each: it holds her, shows its chewing as patches of the terrain named for where the plant is, hurts her at each bite, lets her go and stays shut a while.

### Projectiles and effects

- Samus's projectiles: the beam with each combination of properties, missile, super missile, bomb, power bomb, and
  each special attack.
- Enemy and boss projectiles: settings on `Projectile` where they suffice, a class in the owner's folder where they
  do not; one several enemies fire goes in `game/enemies/` itself (`DudShot`).
- Effects: explosions and death bursts; dust, splashes, bubbles and lava spray; hit sparks; speed echoes; falling
  debris and shed parts; drop sparkles.

### Samus and the screens

- Samus: section 6. The old code's pose list and movement types reduce to the engine's standard states plus hers,
  with facing and aim as separate values.
- `GameMode`s: section 4. `Cinematic`s: the intro, Ceres destruction, the ending and the credits.
  The departure from Ceres (`CeresDeparture`) is a mode laid over play, which goes on beneath it: Samus stands
  held on the elevator for sixty updates, the screen's darkness goes from fully lit to black over the tilting shaft
  a level an update, and on the
  update it reaches black her leaving is saved, the countdown stopped and the destruction (`CeresDestruction`)
  begun, which is also where time running out on Ceres leads, with Samus still aboard. Time running out
  (`TimeUpMode`) is laid over play too: play goes on for the eleven updates of its white-out, which is the
  countdown's own (`Escape.StepWhiteOut`) and is shown by the HUD, so that a door or a refill that takes play from
  beneath it leaves the screen as white as it was and the time up that comes back, as on Zebes it does on the
  next update of play, goes on from there; then nothing plays while the white screen goes black a level an update,
  and on the update it is black the countdown stops and what follows begins. Time running out on the update the
  pause's darkening goes black has no white-out: the time up begins at its fade to black. The intro
  (`Intro`, written across three files: its pages, the scenes between them, and the flight to the colony) is what a
  new game begins with. Its two flashbacks are rooms played by Samus herself from recorded input, each with the
  thing she met there in it: `IntroMotherBrain` (an enemy) and `IntroEgg` (a room object), both in
  `game/cinematics/` because they exist only for the intro, as do the two rooms the flashbacks play in
  (`intro_mother_brain_room.tscn`, `intro_discovery_room.tscn`), which a flashback's recording names with the entry
  point `Start`. The ending and the credits are one cinematic
  (`Ending`, written across four files: its order of events and what it shows, the escape and explosion, the
  credits and Samus waiting, and her reward and sign-off). It follows the gunship leaving Zebes: the ship tells the
  room's `ZebesDeparture` sequence, which takes the screen's darkness from fully lit to black a level an update
  and tells the `Escape` service she has left, and the
  service takes down the clear time, the share of items found and whether the animals escaped for the ending to
  show. On the cartridge the ending does not end, the game left on her sign-off; here start on that last screen
  leaves for the title, the game's last save made as though she had saved in her gunship, refilled there, with the
  game's completion recorded in it (`StoryEvents.GameCompleted`, which changes nothing of play, #4619). Shoot or start
  held through the credits fills the opening's circle (`HoldToSkip`) and ends the roll as its end does (#4618).
- The pause screen's map and equipment pages, the HUD, the minimap and message boxes: section 8.

### Not carried over

Things in the old code that are not things in the game: "held place" objects, slot hand-overs and other storage
left-overs; the old compatibility module's contents as a set (each is re-examined, and only an oddity that touches
something the engine owns reaches `game/compatibility/`); scroll "extension" objects; block "extension" tiles;
item containers as types of their own; room "states" as separate rooms; debugger save states
and the old input recording tools.

Doors and elevators were first built from the general kinds alone. Full parity with the cartridge needs the passage
through a door and an elevator's ride update for update, which those kinds cannot say, so each is now a kind of this
game's own (`Door` with its `DoorTransitionMode`, and `Elevator` with its `ElevatorJourney`). The engine's `Carrier`, which
the elevators and the tube were first built from, was removed with its player state once nothing used it: the engine
keeps no kind that nothing uses. For the same reason the movements of following a path, homing in and flying in a
wave, the wrapping counter, the tint effect, the scenery object and the player's pushed and scripted states were
removed: a kind is built when something needs it.

**Why, and extending it.** This section is the worked example of sections 0 and 2 applied to the whole game, so
that placing a thing is looking it up, not deciding. It was built from the old code's lists of names, not from
reading every behaviour, so expect to find things it misses or misplaces. When that happens, run section 2 on the
thing, apply move 1, place it, and correct this section. If a thing listed here turns out, once understood, to be
two things or to be an existing type with a setting, the list is wrong, not the rule.
