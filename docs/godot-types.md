# Godot type system

The kinds of thing the project is made of: what each one is, what it owns, what it must not do, and where it goes. It
sits under [the manifesto](manifesto.md) and beside [the architecture guide](godot-architecture.md).

**Work extends this system. It does not invent beside it.**

- Section 2 decides which type a thing is. Section 10 places the kinds of thing the game has.
- The system is closed at the top: no new shared service of the engine's, no new top-level folder, no new category of
  thing.
- It is open everywhere below that. When something new is not covered by a section, extend the section by the reasoning in
  section 0 and its own note, **Why, and extending it**, and write the addition here in the same change.
- Which type a thing is depends on what it is in the game, never on where the old code filed it.

**What belongs in this document.** What no class can say about itself: which kinds there are, how to choose between
them, who owns what, what each must not do, and the orders in which things happen. How a class works, its settings, its
cues and the oddities it reproduces are in that class's own remarks, beside the code they describe, and are not told
again here. A new class of a kind listed here needs no entry.

## 0. How this system was designed

Every section below was produced by the same few moves. To extend any of them, make the same moves.

**The goal.** The project is a metroidvania engine with Super Metroid as its first game. So every decision is judged
twice: does it make Super Metroid play right, and does it leave the engine something a different game would want.

**The moves.**

1. **Take a thing apart into the independent things it is made of.** A door looked like one thing. It is a solid
   object that takes damage, and a region that leads to another room, and neither needs the other. Whenever one
   thing has two jobs that could exist apart, it is two things. The test: can you imagine either half used alone?
2. **Turn differences into settings, not types.** Blue, red, green, yellow and grey doors are one `Barrier` with
   different numbers. When several things differ only in amounts, in which kinds they accept, or in which of a few
   choices they take, they are one type with settings. A new type is for a new behaviour, never for a new value.
3. **The engine owns the rule; the game owns the names.** The engine knows that a barrier is damaged by listed hit
   kinds. It does not know what a missile is. Anything that is a list of this game's particular things (weapons,
   items, liquids, bosses, events) is a name the game supplies, and the engine's rule refers to names.
4. **The thing whose state changes owns the behaviour.** The room reports heat; the player takes the damage. The
   projectile delivers a hit; the target decides what it does. Nothing reaches into another thing to change it.
5. **Shared logic moves down.** If two things of this game do the same thing, ask first whether it belongs in the
   engine: in their base class if they are the same kind of thing, in a component if they are not.
6. **A state holds its own data.** Anything with modes is a state machine, and data that only means something in
   one state exists only in that state. If a combination of fields can describe something impossible, the design
   is wrong.
7. **Values live in files.** Behaviour and structure are in the project; every number and word is in a data file.
8. **Start from the plain version.** The engine does what a sensible new game would want. Super Metroid's oddities
   are added on top, in the game's code, through a named place the engine offers.

**When something does not fit.** In order: check whether it is really two things (move 1). Check whether it is an
existing type with a setting it lacks (move 2), and add the setting. Check whether an existing type's rule needs
one more choice, and add the choice. Only when it is a new behaviour that no listed type has does it become a new
kind, component or state, added by section 9's recipe, and placed by the question "would a different metroidvania
want this, unchanged?"

## 1. Project structure

| Layer | What it is | Rule |
| --- | --- | --- |
| `core/` | What the game shares with the asset extractor and the map maker and needs no Godot: exact numbers (`Rebirth.Core/Shared/`), the classes of the data files (`Rebirth.Core/Values/`, laid out as `engine/` and `game/` are), how they are read (`Rebirth.Core/Json/`), and the randomizer's logic (`Rebirth.Randomizer/`). | References neither Godot nor the game. |
| `godot/engine/` | A metroidvania engine: the loop, collision, rooms and world logic, every game system and piece of shared logic, and the bases that say what an enemy, a player, a projectile, a pickup, an item and a room object are and do. | Contains nothing a different metroidvania would not also want. It never names Samus, an enemy, an item or a room of this game, and never references `game/`. |
| `godot/game/` | Super Metroid, in code: the particular things, each a thin class on an engine base plus its own behaviour. | Holds only what is specific to this game, including `game/compatibility/`. |
| `godot/assets/` | Super Metroid's art, audio, room layouts and every value, made from the player's ROM. | Never committed, never shipped. Plain files in neutral formats. |

```text
godot/
  engine/
    core/          the session, the loop, the modes, progress, saves, options, renderer, the start of a game
    shared/        random numbers, hits, statuses, timelines, names
    collision/     CollisionWorld, Collider, Mover
    input/         InputSampler, GameInput, GameAction, the input sources
    audio/         AudioDirector
    content/       ContentLibrary, the assets tree, the mods, the asset formats
    actors/        Enemy, Projectile, Pickup, Effect, Remains
      player/      Player, its standard states, Inventory, Weapons
      movement/    the shared ways of moving
      components/  Health, StateMachine, State, TimelinePlayer, ActorVisual
    world/         Room, Terrain, Liquid, RoomEffect, Backdrop, Camera, RoomExit, RoomObject, RoomSequence, the lights
      objects/<name>/    the general-purpose room object kinds
    ui/            what screens are made of
    tests/         checks of the engine, using only its own stand-in content
  game/
    SuperMetroid.cs, game_definition.tres    this game's GameDefinition, the one thing the engine is pointed at
    samus/         Samus, her states, weapons, abilities, visuals
    enemies/<name>/  bosses/<name>/  objects/<name>/  rooms/<area>/  effects/
    hud/  pause/  menus/  cinematics/  escape/  maps/  settings/  assists/
    data/          the names this game's code refers to
    randomizer/  saves/  sprites/  musicpacks/  filters/    a randomized world; what players import
    compatibility/ this game's oddities that plug into the engine
    tests/  tools/ checks and recordings, never in an exported game
```

- A folder for one thing holds that thing's scene, scripts and settings, and nothing else. Something only one thing
  uses lives in that thing's folder: its states, a projectile only it fires. Something several things use lives in
  the shared folder for its type.
- C# files are named for their one class. Scenes and resources use Godot's snake_case. Namespaces follow folders as
  far as reading well allows: the player's files are in `Engine.Actors`, and the game's enemies and bosses are all in
  `Game.Enemies`.
- **This game's names** (equipment, amounts, hit kinds, areas, bosses, story events, music, sounds, actions) are
  lists of constants in `game/data/`, one class per list. Code refers to the constant; data files, scenes and saves
  write the name itself. Every name is lower-case words joined by underscores, because a name is also a file name
  and a key in a text file. A boss's defeat is the fact `<boss>_defeated`. A sound only a data file names is named
  there and not in the list.

**Stripping the game.** Deleting `game/` and `assets/` leaves an engine that still builds and passes its own checks. The
game is named by one project setting (its `GameDefinition`), not by engine code.

**Engine or game.** Is it a system or shared logic, or is it one particular thing?

- An engine base class distils what its kind of thing is and does, completely enough that a new game's version is
  a thin class on top. `Enemy` is what a metroidvania enemy is. The Waver is only what makes a Waver a Waver.
- The engine never contains a list, a count or a name of this game's content.
- The engine holds nothing that nothing uses. A kind, a setting or a default no game code reaches is removed.
- The test for a single line of code: would a different metroidvania built on this engine want it, unchanged?

**The compatibility layer.** Some of this game's behaviour is odd in a way no new game would want, yet it touches
something the engine owns: how a collision edge is tested, how a sound request is refused, what number is drawn next.

- The engine does the plain, sensible thing, and where this game needs something else it offers a narrow, named place
  to supply it: an option on a call, or a small interface the `GameDefinition` answers.
- `game/compatibility/` holds this game's answers, each a small class named for what it does in the game, whose remarks
  say what it reproduces: the cartridge's random numbers, how it reads Samus's body and speed, its angles and colours,
  its view for enemies, its scroll cells and explored maps, its way with sound.
- An oddity that belongs to one enemy, item or object of this game is not compatibility; it is ordinary code in
  that thing, which is already in `game/`.
- If removing `game/compatibility/` would leave dead code in the engine, that code was in the wrong layer.

**Why, and extending it.** The layers exist so the game can be thrown away and the engine kept. When unsure which layer
something goes in, imagine the fork: the new game has a different hero, different enemies and different rooms, but it
still has a hero who runs and jumps, enemies with health, rooms joined by exits. If the new game would keep the thing
and change only its numbers and looks, it is engine. A new top-level folder is never the answer; a new subfolder under an
existing one is, when a new kind of thing appears.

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
8. Is it a region with no body? Leads to another room: **`RoomExit`.** Does one thing on entry: **`Trigger`.** A body of
   liquid: **`Liquid`.** A room-wide condition: **`RoomEffect`.** A screen whose scrolling something changes:
   **`CameraZone`.** A screen the display alone is kept from or shown: **`ScreenClosedToDisplay`**,
   **`ScreenShownToDisplay`.** A height the view is kept above: **`ViewFloor`.**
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
keeps landing on question 11 and none of section 5's kinds fits, that is the signal for a new room object kind.

## 3. Rules for every class

**Access**

- Members are private unless another type has to call them.
- State is changed only through its owner's methods. No public setters on gameplay state, no public fields.
- Nothing is made public only so a test can read it.

**Inheritance**

- The engine's bases (`Player`, `Enemy`, `Projectile`, `RoomObject`, `Pickup`, `Effect`, `State`, `GameMode`,
  `RoomSequence`, `RoomEffect` and the few narrower ones sections 4 to 8 name) each hold everything their kind of thing
  shares.
- The game may have a shared base class of its own, where several of its things are one kind of thing and only this game
  has that kind: its Space Pirates share one. Each such base is first considered for the engine: if a different
  metroidvania would want it, it goes there.
- No base class that only shares helpers. Behaviour shared by different kinds of thing is a component.
- A variant that differs only in values is the same scene with a different data file, not a subclass and not a
  second scene.
- Taking part in a phase of the game loop is an interface, never an empty virtual method.
- A capability one thing asks of another (can be latched onto, can be stood on, can be frozen) is an interface.

**Size**

- One entity per thing the player sees as one thing. Parts are child nodes.
- A class does the job this document gives its type. A second job belongs to another listed type.

**How the engine's code spells these rules**

- **Exact places beside Godot's.** Everything placed in a room has `new PixelPosition Position`, hiding `Node2D`'s
  floating-point one. Gameplay reads and writes the exact one only; `EntityNode.Show` copies it to the node once per
  update for drawing, and `EntityNode.StartingPlace` reads where a scene placed the node, once, as it enters its
  room. Nothing else reads a node's own position.
- **Distances in files** are plain numbers of pixels, turned into `Pixels` as they are read. No arithmetic is done on
  the number.
- **What every placed thing shares** is in `EntityNode`, a set of functions the bases call, not a base class.
- **Small interfaces name capabilities:** `IRoomEntity` (enters a room and has a place), `IPlaced` (present only
  when a condition holds), `IHittable` (takes hits), `ITriggerTarget` (can be told a word), `IMoves` (a movement
  component).

**Why, and extending it.** Shallow inheritance keeps each base class an honest statement of what a kind of thing is. The
pull, when several things share behaviour, is to make a family base class; the answer is usually a component, or more in
the kind's own base if all of that kind have it. Access is tight so that the only way to change a thing is to ask it,
which is what keeps move 4 true.

## 4. Values, resources and core

### Values

| Type | What it is |
| --- | --- |
| `Pixels`; `PixelPosition`, `PixelOffset`, `PixelVelocity`; `PixelRect` | An exact distance along one axis, whole pixels and a fraction, never a float; a place, a distance and direction, a signed speed; a whole-pixel rectangle. |
| `Facing`, `Aim` | Left or right; where a weapon points. Used by every actor. |
| `Countdown` | A timer in updates. |
| `GameRandom` | The gameplay random generator, one per session. Cosmetics never use it. Its sequence is the game's (`IRandomSequence`). |
| `GameAction`, `GameInput`, `Pointer`, `Touch`, `Rumble` | An action by name; one update's input; the pointer and the fingers in it; a rumble the player feels, which nothing in play reads. |
| `GameClock` | The count of updates played. |
| `Hit`, `HitKind` | One hit being delivered; a named kind of damage. |
| `Condition` | A yes-or-no question about the game's state, held as data. |
| `RoomEntry` | How the player arrives in a room. |

**Hits carry several kinds.** A hit carries every kind that is true of it, general and particular together: a charged
beam that is ice, wave and plasma carries beam, plasma, ice, wave and charged. What is hit holds a list of reactions, each
for a set of kinds. The reaction that applies is the one whose kinds the hit all carries and that names the most of them.

**Conditions are data.** Nothing writes its own check of the game's state. Whether a barrier is sealed, whether a
placed thing is present, which settings a room uses, whether a trigger fires: each holds a `Condition`.

### Resources

Definitions, which hold values and never change while the game is played: `EnemyValues` and the other values classes,
`DropTable`, `WeaponStats`, `ProjectileTrail`, `ItemType`, `PickupType`, `BlockType`, `LiquidType`, `Area`, `FrameTimeline`, `DemoRecording`,
`PixelFont`, `GameText`, and the `GameDefinition`, the one thing the engine is pointed at.

**Drops follow need.** A `DropTable` is rolled with `GameRandom`. A pickup the player has no use for is not offered, and
its chance goes to the others as the table states; a table may favour a pickup while an amount is low. Both are rules of
the engine's drop table, with their numbers in the game's data.

### Core

| Type | Owns | Does not |
| --- | --- | --- |
| `GameSession` | `Progress`, `GameRandom`, `GameClock`, `SoundRequests`, the current `Room`, the player, `Camera`, `ShownView`, the world's index and layout, and the game's session services. Builds everything a play session needs and hands each object what it depends on. | Hold gameplay rules, or name anything of a particular game. |
| `GameLoop` | The fixed order of phases, and which of them run this update. | Know what any participant does inside its call. |
| `GamePicture`, `PictureFilter` (base) | The picture a session is drawn into, and what the window shows of it. | Know what a filter draws. |
| `Renderer` | The rendering method and driver a game runs on. | Know which renderer a game chooses, or why. |
| `GameMode` (base) | One top-level state of the game, and its screen. | Reach into another mode's state. |
| `Progress` | Every remembered fact, by name, the map explored, and play time. | Decide consequences. |
| `SaveFile` | The save slots. | Exist as live state during play. |
| `Options`, `SettingValues` | The bindings and the game's settings, one set shared by every saved game. | Change during an update. Know any setting's meaning. |
| `SoundRequests`, `ISoundFlow` | Where gameplay asks to hear something; the game's way of deciding what is let in and when it starts. | Play anything, or depend on a sound device. |
| `ISessionService` | What a session-long service of a game's is: begun again with the session, stepped once for each update of play, and able to ask to take play over. | Belong to a room. |
| `IRoomPlay`, `PlayTerms` | What plays a room and has a part in its update; what may follow from one update of play. | Step the room's own things. |

This game's session services are listed in `SuperMetroid.CreateServices`, `Escape` (the countdown) and `ElevatorJourney`
(a ride that outlasts its room) among them. One is a service only because what it holds outlasts a room.

**The world's layout.** How the world of one game is put together is one value, `WorldLayout`: where each exit leads, what
item lies at each place, and where each room lies on the maps. It is a fixed fact of a game, kept with its save, and never
changes while it is played. The rooms' scenes are its template: `WorldIndex` reads them once and gives the authored world,
or makes any other, refusing one that leaves out or adds an exit, a place or a room. Play asks the layout, never the
scene. The randomizer makes a new file's layout, once, as the file is begun.

**The modes.** The engine has `PlayingMode` (owns the room being played and steps it), `MessageBoxMode` and `Cinematic`
(base). Every other mode is the game's. What play hands over to is the mode the `GameDefinition` makes: for a passage
between rooms, a pause, a death.

- **Laid over, or replacing.** A mode says which mode it is laid over (`Keeps`). That mode stays on screen, is not
  stepped, and is told when control comes back (`Resume`). Any other hand-over ends the mode that finished, and
  everything it was laid over. The player lasts the session.
- **Play beneath another mode.** A mode laid over play that lets play go on beneath it plays it by
  `PlayingMode.PlayBeneath`, one whole update at a time, on the terms it gives (`PlayTerms`).
- **One thing follows from an update.** Where more than one thing would take play elsewhere on the same update, the
  order is: a save from having no energy; a session service's mode; a message; an exit entered; the pause. A player with
  no energy does not begin to die on an update that is going elsewhere: they are asked again on a later one, and the
  update that withheld it does not count toward the play time.
- **Asking, not reaching.** A room object does not start a mode. It asks the session: `RequestMessage`,
  `RequestQuestion`, `RequestSave`, `RequestPause`. The mode in control takes the request and acts on it.
- **Energy gone.** A hit that takes the last of the player's energy is a hit like any other. What follows from having
  none is settled once in each update, by the room, when its sequences have played: the player is saved if what they are
  saves them, and otherwise begins to die.
- **A message stops the update.** One asked for by the time the room's objects have played is shown there, and the rest
  of that update is played, with the input it began with, once the message hands back.
- **Where a game plugs in** is always the `GameDefinition`. It is abstract, and what a game must always say has no
  default of the engine's behind it.

**What is remembered.** A room forgets everything when it is left: enemies return, blocks regrow, barriers close. The only
things that survive are facts in `Progress`.

- Anything that must survive has a setting, "remembered as", holding a name, given where the thing is placed. It is
  unique across the whole game, and the game does not start if a name is shared or a thing that must be remembered has
  none.
- A thing asks `Progress` about its own name when its room is set up and sets itself up accordingly. Nothing else
  restores it.

**Why, and extending it.** These are the things with no body. `HitKind`, `Condition` and "remembered as" exist for the same
reason: each replaces a pile of special-case code with one piece of data that many types read. A hit that needs a new
consequence is a new reaction. A new question about the game's state is a new `Condition` choice. If you find yourself
writing `if` over the game's state inside a barrier, a room or a trigger, the condition is missing a choice; add it there,
not in the caller.

## 5. World

### Room

A scene, one per room of the game.

- **Owns:** its `Terrain`, its placed enemies and room objects, its exits, zones and triggers, its `Liquid`,
  `RoomEffect`s, `Backdrop` and `RoomSequence` if any, its music, its place on the map, its `CollisionWorld`, and the
  lists of live enemies, projectiles, pickups and effects.
- **Manages:** setting itself up when entered, placing the player from the `RoomEntry`, admitting and removing live
  things, deciding which enemies take a turn, marking the map, starting an earthquake when asked, and tearing itself down
  when left.
- **Steps, in this order** (`Room.Step`, `Room.Finish`):
  1. The opening: the liquid moves; sequences and projectiles with a part in it (`IOpeningStep`); the session services
     that open an update (`IUpdateOpener`).
  2. The room's effects, all but those that step as the update ends, and the liquid's pictures.
  3. The first part of the player's update: the input is read and weapons fire.
  4. The player's own shots.
  5. The enemies, and as their pass ends the effects left to be seen.
  6. The rest of the player's update: they move, and the change of state takes effect.
  7. Triggers and exits.
  8. Every other projectile, pickups and remains.
  9. Room objects, the terrain and the backdrops. A message asked for by now is shown here, and the rest waits for it.
  10. The enemies' shots tried against the player, then the player's shots against the enemies'.
  11. What a projectile and then an enemy has left for the end (`IClosingStep`).
  12. The sequences that play before the view; the view follows the player; the session's services; the other sequences.
  13. The settling of a player with no energy, the shaking, and what leaves and arrives.
- **Draws at set depths** (`RoomDepth`). A thing has the depth of the room's things unless it takes another of those
  listed there; no thing picks a depth of its own outside them.
- **Does not:** contain any enemy's or object's behaviour, or carry state to the next room.

**What is held still** while the rest runs is said in groups (`Stopped`): the player, the enemies, the player's shots, what
the enemies launch and leave, and the room's objects, animations, colours and surroundings. The player's state and the
room's sequences say what they hold; something told a word that can act only in a held group's turn waits for it.

**One room, several versions.** A room can differ by what has happened. It is still one scene.

- Anything placed in a room may have a "present when" `Condition`. When the room is set up, a thing whose condition
  is false is not there.
- The room's own settings are an ordered list of versions (`RoomVersion`), each with a `Condition`; the first whose
  condition is true is used, and the last has none.

**A room's place on the map.** The room turns the player's position into a cell; `Progress` records it; `MapView` draws
it. This game reads every map through `AreaMaps`, which draws a world laid out anew from the pieces of its rooms.

### Terrain and blocks

- `Terrain` is the room's tile grid. It owns every tile's collision kind, the live state of every block, and the
  drawing of its tiles. Nothing else holds tile data. The layout is an asset; a room scene never stores its tiles.
- A plain tile is data: empty, solid, or a slope with a height per pixel column.
- A **block** is a reactive piece of terrain, placed as one unit with a `BlockType`. It is not a node.
- A `BlockType` is a combination of these rules and nothing else. The rules are the engine's; the hit kinds, powers
  and abilities a block type names are the game's: solid or passable; what breaks it; what follows breaking (gone, or
  regrows); what is remembered; what it is hidden until; how it looks and is heard; what it does on contact (hurts,
  carries, pulls, slows); and what may latch onto it.
- `Terrain` does not know the player, enemies or weapons by name. It is told "this rectangle touched you" or "this
  `Hit` landed here" and answers from the block's rules.

**Terrain that changes.** A layout holds named patches: a rectangle of tiles to put in place of what is there. Anything
may tell `Terrain` to apply one or take it back by name. Nothing edits tiles one at a time. A change that plays out over
some updates is a `PatchSequence`, handed to the room to play, so it outlasts what set it off.

### RoomObject (base)

A placed, interactive fixture of a room that is not an enemy. One folder per kind: `engine/world/objects/<name>/` for a
kind any game would use, `game/objects/<name>/` for one only this game has.

- **Owns:** its position, its colliders, its own state machine, its visuals, its settings.
- **Does not:** act on its own as an enemy does, or change another object's or the room's state except through
  their methods.
- **Its turn:** with the room's objects, after the player and the projectiles, unless its kind or its placing says it acts
  with the enemies. What the player does to it is found before its turn, held still or not (`MeetPlayer`); what follows
  waits for the turn.

| Kind | Manages |
| --- | --- |
| `Barrier` | A solid object with health that only certain damage wears down, or that opens when told to. |
| `Item` | Granting its `ItemType` when the player touches it. |
| `Station` | Holding the player while it works, then granting or recording the result. |
| `Spawner` | Producing enemies at a place by a rule. |
| `Hazard` | Hitting the player on contact, without being killable. |
| `BossEncounter` | Starting the boss and recording the defeat. |
| `Relay` | Turning a word it is told into a patch of the terrain. |
| `Creature` (base) | A harmless animal that moves by its own behaviour and cannot be hurt. |

**Barriers and exits.** A door is two separate things, and neither knows about the other.

- A `RoomExit` is a region at the edge of a room. Play asks the session's layout where it leads, and the game for the mode
  that takes the player through. Every way out of a room is one, whether or not anything stands in front of it. This
  game's are `Door`s, with a passage of their own (`DoorTransitionMode`).
- A `Barrier` stands wherever something must be got through. Its settings say its health, what each kind of hit takes off,
  what condition holds it shut or open, what opens it, whether it comes back, what it is remembered as, what it tells as
  it opens, and how it looks and sounds.

**Things built from these, not types of their own.** Apply move 1 before adding a kind.

- An item held in a shell is an `Item` with a `Barrier` around it. An item hidden in the wall is an `Item` behind a block.
- A boss room's locked doors are `Barrier`s held shut by "this boss is not defeated".
- A switch is a `Barrier` with one health whose opening tells another barrier something.
- A wall that falls is a patch of the terrain.

An elevator and a door's passage were first built from the general kinds alone. Full parity needs them update for update,
which those kinds cannot say, so each is a kind of this game's own.

### RoomSequence (base)

A scripted sequence belonging to one room, beside its room's scene. It calls the methods of the room's objects, terrain,
effects and camera at the right moments, and records a story event when it finishes. It does not hold behaviour that
belongs to an object in the room, or exist outside its room.

### Other room parts

| Type | Owns and manages | Does not |
| --- | --- | --- |
| `Liquid` | A body of liquid, of a `LiquidType`: its level, its rise and fall, and whether a point is submerged. | Apply physics or damage. |
| `RoomEffect` (base), `OverlayEffect` | A room-wide condition: its look, that it is active, and any ongoing damage it does. | Reach into the player or enemies. |
| `Backdrop`, `BandedBackdrop`, `TurningFloor` | What is drawn behind the room. | Affect play. |
| `Camera`, `IScrollCells` | The view play scrolls by; how each screen lets it in. | Know why a screen changes. |
| `ShownView` | The part of the room on the display, which may be larger than the camera's view. Which enemies take turns and how far shots go are decided by it only where play is not held to the cartridge's (`GameSession.PlayView`). | Move the camera. |
| `ViewReach`, `HiddenArea`, `ScreenClosedToDisplay`, `ScreenShownToDisplay` | What a wide display may show of a room that the cartridge would not. | Affect play. |
| `CameraZone`, `ViewFloor` | One screen, told how to let the view in; a height the view is kept above. | Hold the screen's state, which is the room's. |
| `Trigger` | A region that tells something a word when the player enters or touches it. | Hold logic. |
| `Standing` | Where something stands among the room's things, against the player. | Say where a picture lies against the tiles. |

**Why, and extending it.** A room is a container that forgets. That one decision is why "remembered as" and "present when"
exist: one rule for surviving and one rule for being there. The room object kinds are deliberately few and general,
because most fixtures turned out to be a `Barrier`, a `Station` or a combination. A fixture needs its own kind only when it
has behaviour none of them has. When a block needs a new rule, the question is whether it is still "a tile with a rule" or
has become an object; if it needs its own state machine, it is an object.

## 6. Actors

### Player (base)

The engine's player controller: what a metroidvania's player character is, in `engine/actors/player/`. It is abstract
where a game must give its own answer.

- **Owns:** position and velocity, facing and aim, the state machine that says what the player is doing, the
  `Inventory`, the `Weapons`, health, hurt and invincibility, ongoing damage, colliders, and the `ActorVisual`.
- **Provides the standard states:** standing, running, crouching, crawling, changing posture, turning, jumping, falling,
  turning in the air, wall jumping, knocked back, held, using a station, dying. A game adds its own.
- **Standard mechanics are properties,** switched and tuned by the game, and each may name the equipment it needs. A
  game ties an item to a mechanic by naming it there, with no code.
- **Being moved.** Anything that moves the player against their will asks for the matching state and passes its data.
  Nothing sets flags or velocities on the player.
- **Does not:** know any enemy, boss, room object or item by type, or contain anything only Samus does.

**The order of an update.** It has two parts, with the enemies between them. In the first weapons fire, from the state, the
place and the aim the last update left, and then the state is asked what the input wants of it. In the second the player
moves, as the state they are still in, and settles where that leaves them; only then does a change of state take effect,
by this rank: the state's own end; something that interrupts the player, as a knockback; what the movement itself met; what
the input asked for; what the state does unasked. The state entered first moves on the next update. `ChangeState` is for
whatever takes the player over at once.

**The body as a weapon.** A body power, while active, makes the player's own body deliver a `Hit` of a named kind to what
it touches.

**Ongoing damage** (heat, a damaging liquid) is gathered over the update and taken once, by the player, who decides what
cancels it.

**Input actions.** The engine names the actions its standard states need, and the menus' own; a game adds its own. States
read actions, never buttons.

### Samus

What only she does: her states, her weapons and equipment, her body powers, her looks, her colours, and how the cartridge
moves her, in `game/samus/`. The morph ball is the engine's crawl, shown as a ball. Equipment changes what a state does; it
does not add states. Her own children are `SamusGrapple`, `SamusXray`, `SamusVisual`, `SamusFlare` and `SamusSuitLight`. A
movement rule the cartridge has not, which a mod may switch on, is one of `SamusRulesData`'s.

**The Spacetime Beam** is this game's own design, not the cartridge's memory corruption: it works in any room.

### Enemy (base)

One scene per enemy in `game/enemies/<name>/`, per boss in `game/bosses/<name>/`.

- **The base owns** health, reacting to a `Hit` by its `Reactions`, being hurt and flashing, statuses such as frozen,
  dying, dropping from its `DropTable`, contact damage, and being stepped by the room.
- **The concrete enemy owns** its behaviour, its position and velocity, its colliders and its visuals.
- **Does not:** read or write another enemy's state, depend on its place in any list, or reach into the player. If
  two enemies must cooperate, one owns the other as a child, or they share a link set when the room places them.
- **Which enemies take a turn** is settled once, as the update opens and before the player's input.
- **A boss is an `Enemy`.** One scene. Its parts are child nodes with their own hurtboxes. What it does to the room (the
  camera's limits, doors, lights, the alarm) is not in it: it tells the things listed on it a word, and a room object or
  the room's sequence acts on it.
- **Colour and strength variants** are one scene with different data files.

**Solid actors.** Any actor may have a solid collider, switched on or off, which blocks the player and can be stood on. A
frozen enemy is one.

**Shared movement.** Ways of moving that more than one enemy uses are components in `engine/actors/movement/`, each an
`IMoves`. One no enemy uses any more is removed.

### Projectile (base)

- **Owns:** its position and velocity, its side, the `Hit` it delivers, its settings (how it meets terrain and targets,
  how it moves, when it ends and what it leaves) and its visuals.
- **Does not:** decide what its target does about the hit, or know its target's type.
- **When it hits.** The player's shot delivers its hit as it moves, but to enemies in the enemies' own turns. An enemy's
  shot is tried against the player once, when everything has moved.
- What the cartridge makes one of an enemy's shots, and that shots and the player meet as one, is a projectile here too,
  even where it looks like part of the enemy.

### Pickup (base), Effect (base) and Remains

- A `Pickup` gives its `PickupType`'s amount when touched, and does not last.
- An `Effect` plays its timeline and is gone. It does not collide, deal damage, change anything in play, or draw on
  `GameRandom`; if it did any of those it would be a projectile or an enemy.
- `Remains` play out an enemy's death, then leave its drop.
- **Places.** A room may keep a count of places for what its enemies launch and leave, and another for its objects, as the
  cartridge does; with none free the thing is not made.

### Components

| Component | Job |
| --- | --- |
| `Collider` | A rectangle with a role: body, hurtbox, hitbox or solid. Holds no behaviour. |
| `Mover` | Moving a body through terrain and solids, one axis at a time, and reporting what stopped it. |
| `Health` | Current and maximum health, and reporting when it runs out. |
| `StateMachine`, `State` (base) | One current state; each holds its own data and names what it changes to. |
| `TimelinePlayer` | Stepping a `FrameTimeline` once per update, and reporting the step and any cue reached. The owner acts on the cue. |
| `ActorVisual` | Showing the frame gameplay selects, hurt flashes, glows and colour changes. Never advances gameplay. |
| `ColliderPoses` | Where a thing's colliders are in each of its named poses. |

**Why, and extending it.** The base classes are the engine's answer to "what is one of these?", written so a new game gets a
working player, enemy and projectile by supplying only what is its own. So the pressure is always downward: when Samus or an
enemy needs something, first ask whether any game's player or enemy would, and if so build it in the base, switched on by
the game. Game-layer states are the exception, kept for things with no general version. What must never happen is the old
shape: one actor made of several entities, state held in flags beside the state machine, or one actor reaching into
another.

## 7. Collision

- `CollisionWorld`, one per room, knows every registered `Collider` and the `Terrain`, and answers overlap questions in a
  stable order. It does not decide what an overlap means.
- `Mover` is the one way anything moves through the room. How a move is tried is an option on the call (`MoveOptions`),
  and what it met is in its result (`MoveResult`).
- **How much of its way a move tries** (`WayTried`). The plain move tries every pixel of the way and stops flush against
  the first thing it comes to. A move tried only where it ends passes what lies on the way: it is how the cartridge moves
  Samus and its enemies. Solids are tried first, then the terrain the body's leading edge would end in.
- Every move of the player's body goes through the player, who keeps what the update's moves reached, so that what is taken
  by a touch can ask (`Player.Reaches`).

**Why, and extending it.** Collision finds; owners decide. That is why there is one mover and one overlap query for
everything, with differences as options on the call. A new need is a new option whose default is the plain behaviour. The
architecture guide has the rest.

## 8. Presentation, audio, input and content

Nothing in this section affects play. A look reads gameplay state and is never read back.

**Screens** (`engine/ui/`, the particular ones in `game/`)

| Type | Job |
| --- | --- |
| `ScreenLayer`, `ScreenCover`, `ScreenFrame` | What is laid out on the standard screen wherever the display places it; a colour over the whole display; black about the standard screen. |
| `ScreenFade`, `ScreenDarkness` | Fading the whole screen; how dark the screen beneath play is. |
| `PixelFont`, `PixelText`, `TypedText` | Words in a font of pictures; typed a character at a time. |
| `MessageBox`, `MessageLettering`, `WrittenMessage` | Showing a message; how it is laid out; the words the game writes. |
| `MapView` | Drawing an `Area`'s map from what `Progress` says. |
| `GameHud` (base), `ScreenControl` | What is shown over play; a control on the screen that holds actions while touched. |
| `ChoiceList` | A list of lines with one marked. Does not act on a choice. |
| `CinematicSprite`, `WidePicture`, `GradedView` | What cinematics are made of. |

A new screen is the game's; a new part two screens share is the engine's. This game's menus are in `game/menus/`, its pause
in `game/pause/`, its HUD in `game/hud/`, and what each setting is in `game/settings/`.

**Colours and light** (`engine/ui/`, `engine/world/`, `engine/actors/components/`)

- **Colours that change are changed by a shader.** A glow, a flicker, a flash or a fade is a list of colours each shown as
  another (`ColourSwap`), handed to what draws the picture (`IRecoloured`), or such steps over time (`ColourSteps`). Where
  one colour of a picture has to become two, the picture has a map of regions beside it. No picture is kept again in other
  colours.
- How lit the world is, is `WorldLight`'s; what a room's light falls on and what stops it are the terrain's
  (`TerrainLight`, `TerrainShadows`, `LightFields`, `AirLight`). Nothing that blocks Samus lets light out the other
  side, but for glass. What gives off light by its surface is a `SurfaceEmission`, and the light it
  throws a `GlowLight`.
- The lighting and the effects in depth can each be switched off on their own (`Look`), and the game is whole without them.
- **An effect drawn in three dimensions** (`game/effects/`, in `ShotsInDepth`'s scenes) is designed from what its pictures
  mean, not from their pixels: a reimagining of the sprite, not a copy of it.

**Audio and input**

| Type | Job | Does not |
| --- | --- | --- |
| `AudioDirector` | Playing the music and the sounds the session's `ISoundFlow` has started. | Affect gameplay by its timing. |
| `InputSampler` | Producing one `GameInput` per update from the player's devices and bindings, or from a recording. | Let anything else read devices. |

**Content** (`engine/content/`)

| Type | Job | Does not |
| --- | --- | --- |
| `ContentLibrary`, `AssetTree`, `PictureNames` | Turning a path into a texture, a sound, a layout or values, through the mods laid over the assets. | Read the ROM or reference the extractor. |
| `InstalledMods` | The mods installed, their order and their options. | Lay its folders itself. |
| `AssetsMaker` (base), `InstalledAssets`, `AssetsSetup`, `AssetsPreparation` | Making a game's assets from a file the player supplies, when they are missing or another version's. | Know what the file is: the game's maker does. |
| `PlayerFiles` | Where the player's own files are kept: with the game, or on the device. | Hold the game's assets. |

**Assets.** Everything of this game that can live in an external file does. They come from the player's ROM, are never
committed and never shipped. Producing them is the asset extractor's job and no part of the Godot project: a computer's
game runs the extractor's program shipped beside it, and the Android game, which alone carries the extractor, calls it in
one place (`RomAssets`).

- The line: **behaviour and structure are in the project; values are in files.** If a thing could be either, it is a value
  in a file.
- Every asset is a plain file in a common format: text, PNG, Ogg Vorbis. No binary blobs, no engine-specific formats, no
  packed archives. Text files use names, not numbers standing for names, and are laid out to be edited by hand.
- The engine defines each format and documents it beside `ContentLibrary` (`asset-formats.md`).
- A scene or resource never holds a direct Godot reference to a file under `assets/`. It holds the file's path
  within the assets tree, on the component that shows or plays it.
- A missing, misspelt or wrong asset or value is an error naming the file and what is wrong, in the editor and in
  the game. Never a blank or a default.

**Values from files, one class for writer and reader.** A thing's values are a class of their own in the shared core. The
extractor writes the thing's data file from that class; the thing reads the file into a new one and holds it (`Values`).

- A node that holds values has one setting: the data file its values come from (`DataFile`). The values are not
  properties of the node and are not exported, so nothing from the ROM is saved into a scene.
- Every file the game reads or writes is such a class, marked `[JsonSerializable]` and `partial`, whose reading and writing
  the generator `core/Rebirth.Json.Generator` writes. No type reads its own file its own way, and no file's JSON is built by
  hand.
- Names are in snake case. Reading, a missing value is an error unless its type is nullable, and a name the class does not
  have is an error unless the class is `[JsonTolerant]`. Comments are allowed.
- A value type that is not a primitive names its own converter, as `Pixels` does. A property of any other kind of type is
  discussed before it is added.

**Why, and extending it.** The community gets Super Metroid as files they can open and change, which is why formats are
plain and named. The extractor and the game are compiled against one class for each file, so a difference between them is an
error when they are built, not when a room loads. So when adding anything with numbers or words in it, make them properties
of its values class; never add a second way of loading data, and never put a value in code.

## 9. Adding something

Each recipe is everything that changes. If a recipe seems to need more, the thing is in the wrong type; go back to
section 2.

- **An enemy:** a folder under `game/enemies/`; a scene; a class deriving `Enemy`; its values class in the core; its data
  file, written by the extractor.
- **A boss:** the same under `game/bosses/`, and a `BossEncounter` placed in its room.
- **A projectile, pickup or effect:** settings on the base where they suffice; otherwise a scene and a class deriving the
  base. A shot one enemy fires is in that enemy's folder; one several fire is in `game/enemies/` itself.
- **A weapon, item, liquid, pickup or hit kind:** a data file or a name, listed in the `GameDefinition`.
- **A block:** a `BlockType` made from the block rules.
- **A fixture:** existing room object kinds placed together, with settings. A new kind only by section 5's note.
- **A room:** a scene under `game/rooms/<area>/`, and a `RoomSequence` beside it if it has one.
- **A Samus state:** a class deriving `PlayerState` in `game/samus/`.
- **A mechanic any game would want:** in the engine first, as a property, state, setting or component of the type
  it belongs to, switched on by the game.
- **A capability one thing asks of another:** an interface beside the type that asks.
- **A compatibility answer:** a small class in `game/compatibility/`, supplying a place the engine offers. If the engine
  offers no such place, add the narrowest one first.
- **A kind of thing this document does not list:** the above, and its entry here, in the same change.

## 10. Where things go that are easy to misplace

Most things are what they look like: a Waver is an `Enemy`, a save station a `Station`. These are the ones that are not, or
that could have gone two ways.

| Thing | What it is | Why |
| --- | --- | --- |
| The husks of Tourian (`Corpse`, `DeadSidehopper`, `DeadTorizo`) | Enemies | Shots and bombs set them crumbling. |
| The face blocks; the Chozo statues that come to life; the Tripper and the suspensor platform; the shutters | Enemies | Each is hit, frozen or acts on its own. The game has no platform that is not an enemy. |
| Mother Brain's glass and turrets; Draygon's wall cannons; the eye of an eye door | Enemies | Shots are counted against them. The eye door's cap is a `Barrier` held shut until the eye is gone. |
| Botwoon's segments; a Nuclear Waffle's links; a Kago's bugs; the tubes of Mother Brain's room | Projectiles of their owner's | The cartridge meets them as an enemy's shots. |
| A Squeept's flame | A `RoomObject` that acts with the enemies | It takes its own turn, and is never frozen. |
| The pipe bugs | Enemies that go back into their pipes | Only Rinkas come from a `Spawner`. |
| The plants that seize Samus (`SamusEaters`) | Blocks, played by a room sequence | They are tiles with one shared behaviour. |
| The Etecoons and the Dachora | `Creature`s | They cannot be hurt. |
| Maridia's glass tube (`GlassTube`) | A room object of its own | A power bomb only arms it; it bursts when Samus next acts. |
| Maridia's transport tube; the rising of acid; the escape's shaking | Room sequences and triggers | They move what other things own. |
| The Tourian entrance statue | Pictures its hall's sequence moves | It does nothing of itself. |
| The light of Samus's visor, rain, fog, a glow | Presentation | Nothing in play reads it. |
| The departure from Ceres, time running out, a death | `GameMode`s laid over play | Play goes on beneath them for a while. |
| The intro's Mother Brain and egg | An enemy and a room object, in `game/cinematics/` | They exist only for the intro, whose flashbacks are rooms Samus plays from recorded input. |

**Not carried over.** Things in the old code that are not things in the game: "held place" objects and slot hand-overs;
scroll "extension" objects; block "extension" tiles; item containers as types of their own; room "states" as separate rooms.

**Why, and extending it.** When a thing lands somewhere surprising, run section 2 on it, apply move 1, place it, and add its
row here if the next person would misplace it too. If a thing listed here turns out to be two things, or an existing type
with a setting, the list is wrong, not the rule.
