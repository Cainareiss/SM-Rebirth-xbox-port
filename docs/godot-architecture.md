# Godot architecture

This is the design guide for the game. [The v1.0.0 manifesto](v1.0.0-manifesto.md) states the goal and
the rules; this document says how the project is built. Where they disagree, the manifesto wins.

The game is written new in Godot. The old C# code is reference material for what the game does: what the asset
extractor reads of it is in `extractor/`, and the rest, deleted with the Classic game, is in the repository's
history. Nothing in its structure is a constraint unless the player could see the difference.

This guide is not complete and is not meant to be. Each section ends with a note, **Why, and extending it**, that
says what the section is protecting and how to decide a case it does not cover. [The type system](godot-types.md)'s
section 0 gives the reasoning behind the whole design. When the work meets something not covered, extend the
section by its note, build it, and write the addition here in the same change.

## Using the old code

Use it to answer questions like:

- How fast does this move, how long does this last, how much damage does this do?
- What does this enemy do, in what situations, with what timing?
- What is in this room, and what happens when you enter or leave it?
- What odd thing does the game do here that a player would notice?

Do not use it to answer:

- What classes, files or folders should exist?
- How many objects is this thing made of?
- What state should an object hold, and in what fields?
- What should things be called?

The disassembly and bank references in AGENTS.md remain available for the same purpose.

## Things that are not carried over

These are the 1994 program's design, or the old code's echo of it. The list is for recognising them, not complete:

- Fixed slot arrays and behaviour that depends on slot position.
- One thing built from several entities because the original needed several slots for it.
- One flat enum of every pose, and lists of pose names standing in for a property.
- A speed size plus a direction flag; a separate direction enum for each kind of movement.
- A mode spread across several booleans and a "none" value.
- One large state object that every routine reads and writes.
- Gameplay changes made inside drawing code.
- Animation "instruction lists" stepped by an interpreter.
- Multi-tile objects made of one real tile plus tiles that point at it.
- Values left over in a reused storage place and read by the next thing to use it.

When one of these produces something the player can observe, keep the observable result, expressed in the new
design, in the one place it belongs (manifesto, section 5). Do not keep the mechanism.

**Why, and extending it.** Every item on this list is a way the 1994 program coped with its machine: fixed memory,
no objects, one routine per frame phase. None is a decision about the game. The list will grow as the old code is
read. The way to recognise a new one: the structure exists to manage storage or to fit the original's routines, and
a person describing the game to someone would never mention it. Add it here when found.

## Project layout

- The project is `godot/`. It has no references to the old code.
- What the game shares with the asset extractor and the map maker, and needs no Godot, is beside it in `core/`: exact
  numbers, the classes of the data files and how they are read (`Rebirth.Core`), and the randomizer's logic
  (`Rebirth.Randomizer`). The game links them in.
- It has three layers: `engine/` (a game engine with nothing of Super Metroid in it), `game/` (Super Metroid in
  code, built on the engine, including its compatibility layer) and `assets/` (Super Metroid's art, audio and room
  layouts as plain, neutral, editable files). `engine/` never references `game/`.
- [The type system](godot-types.md) gives the folder tree, every kind of type the game is made of, what each owns
  and manages, the rules for access and inheritance, and the questions that decide where a thing belongs. Work
  extends that system.
- One folder per thing, one class per file. No folder that collects unrelated things, and no file that collects
  many entities.

## Entities

- **One entity per thing the player sees as one thing.** A boss is one scene with one root script. Its head, arms,
  weak points and projectile spawn points are child nodes of that scene, not separate entities. How many slots or
  objects the original or the old code used for it is not evidence.
- Something is its own entity only when it lives on its own: it can exist, move or die independently of what made
  it (a projectile, a dropped pickup, a spawned minion).
- An entity's node owns its state and its behaviour. No separate state object handed to static routines, and no
  thin entity that forwards to a shared class.
- A thing with modes is a state machine. Data that only means something in one state lives in that state and stops
  existing when the state ends.
- Motion is a signed velocity. A value made of independent parts (facing, aim, what the player is doing) is held as
  those parts.
- Tunable data (speeds, health, damage, timings) is a property of the thing's values class in the shared core,
  read from its data file (type system, "Values from files").
- Live things are the objects that exist now. No fixed tables, slot numbers as identities or "empty" entries.

Every actor scene follows the same skeleton: root node with the actor's script; an `ActorVisual`; collider children
(see Collision); a state machine; any movement components it uses; and the data file its values come from.

**Why, and extending it.** An entity is the unit the player would point at and name, because that is the unit a
person editing a room, a modder changing a file and the owner building a new game all think in. Splitting one
thing across several entities is the old code's shape and is always wrong here. When a thing seems to need more
than one entity, ask what the player sees: one boss with arms is one entity with parts; a boss and the rocks it
throws are a boss and projectiles. When an actor needs something the skeleton lacks, it is a new child with one
job, and if a second actor needs the same child it becomes an engine component.

## The game loop

One coordinator owns advancing the game. It runs on Godot's normal `SceneTree`, from `_PhysicsProcess`, sixty
updates per second. The game's own start draws the picture at most as often as it updates (`Engine.MaxFps`): the
picture changes only on an update, so a screen refreshed faster than that would only have the same picture drawn
again (#4883).

```mermaid
flowchart TD
    G[Godot host] --> P[Phase dispatcher]
    P --> D[Domain dispatcher]
    D --> E[Entity phase entry point]
    E --> S[Entity behaviour and shared services]
    S --> R[Result]
    R --> P
    P --> O[Published picture and sound]
    O --> G
```

| Owner | Responsibility |
| --- | --- |
| Godot host | Engine integration, input collection, device output, presentation. |
| Phase dispatcher | The order of phases within one update, and branching, repetition, suspension and completion. |
| Domain dispatcher | Which of a domain's entities run, in what order, and when a new one is admitted. |
| Entity | Its own state and behaviour, exposed as one entry point per phase it takes part in. |
| Shared service | An operation or state several unrelated entities really share. |
| Composition root | Builds a game session from the `GameDefinition` and hands each object what it depends on. |

- Entities are stepped by the dispatchers' calls. They do not advance themselves from their own `_Process` or
  `_PhysicsProcess`, and Godot's node order, `_Ready` order and signal order never decide gameplay order.
- When another actor's work falls between two parts of an entity's update, the entity has two phase entry points.
  The dispatcher keeps the interleaving; the entity keeps its own logic.
- Phase entry points are typed interfaces. An entity implements only the phases it takes part in; no empty methods.
- Being registered (it exists), taking part (it implements a phase) and being eligible (it runs this time) are
  three separate things. Eligibility is decided at the point of the call, not from a mask taken at the start of
  the update.
- Behaviour that belongs to one enemy lives in that enemy. The dispatcher knows when the enemy runs, never what it
  does.
- Calls are ordinary synchronous calls with immediate effect. Something is deferred only when it really takes
  effect later, and then the place it is consumed is named. No event bus.
- Only complete updates run. Gameplay never takes elapsed time, never interpolates its own positions and never
  skips a phase. When the host falls behind it runs whole updates to catch up, up to a cap.
- Do not replace Godot's `MainLoop`, and do not move gameplay to a worker thread, unless a specific need is shown.

Order matters only where it changes a result. Two places the old code's order is known to matter, to be confirmed
when they are built and kept only if the player could tell: each enemy finishes being hit before it acts, enemy by
enemy, and part of the player's update runs before the enemies and part after. Find the rest per slice; where order
changes nothing, it is free.

### Pausing and waiting

A message box, the pause screen, the X-ray scope, a suit pickup and a host suspend each stop different things and
resume differently. Each is its own explicit state with its own resume point. Do not use `await`, a generic wait,
or one global pause flag (including `SceneTree.paused`) for them.

A state that stops all of play (a message, the pause screen, a room transition) is a `GameMode` laid over the
playing mode: it names the mode it keeps, that mode stays on screen and is not stepped, and control returns to it.
One that cuts off every sound as it opens (a message box whose style says so, this game's pause screen) has the
player ask again for the sounds of what it is doing as play resumes (`Player.ResumeSoundsAfterSilence`): play asks
once the last of a run of messages hands back, before the rest of the update they suspended; the pause, as it
restores play.
Where play is to go on beneath such a mode for a while (this game's pause screen darkens the screen over play
that is still running, and brightens it again the same way), the mode laid over steps the playing mode itself for
those updates (`PlayingMode.PlayBeneath`), on terms that say what it holds off meanwhile (`PlayTerms`: the
player's death, a save from it, the pause, a session service's taking over, the count of the play time), and hands over at once to whatever
play names instead; on its own last update it may take that as its game has it (this game's pause, on the last
update of each of its fades, as the cartridge's does).
A state that stops only some things while play goes on is the playing mode's answer to "what is stopped this
update", which the room is given with the update's input.

### Spawning and removing

For each kind of thing, state when it is created, when it first takes part in an update, when removal takes
effect, and when its Godot node is freed. `QueueFree` is deferred; gameplay removal must not depend on when Godot
gets round to it. A pool that has a limit keeps its limit and its behaviour when full.

### Failures

One guarded boundary at the host. A participant does not catch an error and let the rest of the update continue on
half-finished state, and nothing retries a phase automatically. AGENTS.md's no-dialog error policy applies.

**Why, and extending it.** The loop exists so that the order things happen in is written down in one place and is
the same every time. Godot will happily run every node's own callback in tree order; the moment gameplay depends on
that, the order is hidden in the scene tree and changes when someone rearranges a scene. So the rule for anything
new: if it changes gameplay state, it is called by the loop at a named point, and if two things' order could matter,
their order is stated. Start a new phase or entry point only when something really must happen between two existing
ones; otherwise it joins the phase it belongs to. Do not copy the old code's phases: begin from the simplest order
(player, then enemies, then projectiles, then the room) and split only where a result the player can observe
requires it.

## Shared state and services

- State that several systems must agree on is one instance handed to each of them (one weapon cooldown shared by
  beams, missiles and bombs). Handing it to more consumers must not make it advance more than once.
- Lifetimes are chosen from what the state is for:

| Situation | Lifetime |
| --- | --- |
| Survives room changes and entity deaths | The game session. |
| Rebuilt for each room or encounter | The room or encounter, with defined setup and teardown. |
| Belongs to one actor | That actor. |
| Shared and never changes | A shared definition resource. |

- No process-wide mutable state: no mutable statics, and no autoload used as a global bag. Two sessions (the game
  and an editor preview) must be able to exist at once.
- Dependencies are handed over when an object is built. No service locator, and no "world" object that exposes
  everything.
- Shared code does not mean shared state. A movement routine can serve every actor while each keeps its own
  position.
- **Random numbers.** Gameplay uses one shared generator and the order of draws matters. Cosmetic effects and
  previews never draw from it.

**Why, and extending it.** Shared state is where the old code's worst habits hide: a value several routines happen
to read, living nowhere in particular. Here a shared thing has exactly one owner and a lifetime, and is handed to
whoever needs it. When something new must be shared, decide three things in order: who owns it, how long it lives
(session, room, one actor), and who is handed it. If it must be shared by unrelated systems for the whole session,
it is one of the listed shared services or part of one; a new shared service is a rule change, not an extension.
Most things that look shared turn out to belong to one owner that others ask.

## Collision

The game has its own small collision system. Godot's physics is floating-point and decides its own ordering, so it
is not used for gameplay: no `CharacterBody2D` movement, no `Area2D` signals, no physics layers deciding outcomes.

Everything the game collides is an integer, axis-aligned rectangle or a tile. There are no circles, polygons or
rotation. That is small enough to own.

**Colliders**

- A collider is a child node of the entity it belongs to: a rectangle relative to the entity's origin, placed and
  sized in the editor and drawn there.
- A collider has a role: *body* (moves against terrain), *hurtbox* (can be hit), *hitbox* (hits), *solid* (blocks
  the player).
- A boss's separate parts are separate hurtbox nodes of the one boss scene. A hurtbox says which part it is; the
  boss decides what a hit on that part does.
- Where hitboxes change with the animation, the animation turns collider nodes on and off or moves them. No code
  tables of rectangles per frame.

**Terrain**

- A room's terrain is its tile grid. Each tile kind has collision data: empty, solid, a slope with a height per
  pixel column, or a block that reacts (spike, breakable, crumbling).
- A door cap, a gate or a breakable wall is a `Barrier`: an object with its own collider and health, not a group of
  tiles. The way out behind it is a separate `RoomExit` region (type system, "Barriers and exits").

**Moving**

- Positions are fixed-point: whole pixels plus a fraction, in one position type. No floats in gameplay movement.
  A thing is shown at the whole pixel its place lies in (`PixelPosition.ToDisplay`), as the cartridge shows it: the
  fraction is for moving, never for where a picture is drawn.
- One mover moves a body along one axis by a displacement and reports how far it got and what stopped it. The
  player, enemies and projectiles all use it.
- Any actor may have a solid collider. A solid blocks the player and can be stood on, and when a solid moves, the
  mover carries what stands on it. Platforms, frozen enemies and anything else stood on work this one way.
- Differences between movers are options on the call (how slopes are treated, how much of the way is tried), not
  separate movement routines per kind of actor. The plain move tries every pixel of its way; a move may instead be
  tried only where it would end, which is how the cartridge moves Samus (type system, section 7).

**Overlaps**

- A room has one collision world. Colliders register with it; it answers "what does this rectangle overlap" with
  results in a defined, stable order.
- Whether edges that only touch count is an option on the query.
- The collision world finds overlaps. It does not decide what they mean.

**Prototype**

Build this much, in the engine with stand-in content, before anything depends on it: a player moving on terrain with
slopes; one simple enemy; one enemy with several hurtboxes, as a boss has; shots against all three. If one system
handles those cleanly, continue. If it does not, stop and bring what failed to the owner.

A few collision results in the original come from how it stored things, not from geometry. When a slice meets one,
apply the manifesto's test. If the player can observe it, it is kept: in the one enemy or object it belongs to, or,
if it changes how the engine's collision behaves, as a compatibility answer to a named option on the collision call.
The engine's default is always the plain geometric result.

**Why, and extending it.** The engine owns collision because the game needs exact, repeatable results and Godot's
physics gives neither. It stays small because everything collided is a rectangle or a tile. Two things must stay
true as it grows: there is one mover and one overlap query, and collision only finds things, never decides what a
contact means. A new need is a new option on an existing call with the plain behaviour as its default. A new shape
(a circle, a rotated box) would be a real change to the system and is not an extension. If a case seems to need a
second mover or a special collision routine for one kind of actor, the difference is an option that has not been
named yet.

## Interactions

- An entity affects another through that entity's own methods. Nothing writes another entity's fields.
- A hit is delivered to the target: the attacker's hitbox meets a hurtbox, the target's "take hit" is called with a
  small value describing the hit, and the target decides what happens.
- Nothing tests what kind of enemy or object something is. It asks through an interface for the thing it needs (can
  this be grappled, can this be stood on).
- Signals are for announcing something to whoever is listening (died, room changed), mainly to presentation. They
  do not carry gameplay decisions whose order matters.

**Why, and extending it.** Each thing decides its own fate. That is what lets an enemy, a barrier or the player be
understood, tested and replaced on its own, and it is what lets the fork swap every particular thing out. For a new
interaction, name the two sides and ask which one's state changes: that one gets a method, the other calls it and
passes a small value describing what happened. If both change, there are two methods. If one side needs to know
something about the other first, it asks through an interface named for the question. If you find one thing
switching on what another thing is, an interface is missing.

## Rooms and scenes

- A room is a scene: its `Terrain`, placed entity instances, exits and its own settings. The tile layout is an
  asset the `Terrain` loads, shown in the editor but never stored in the scene (type system, "Assets").
- Scene node order is for the editor's convenience and never decides gameplay order. Where order matters it is
  stated explicitly in the room's data.
- A scene is authored content. Runtime changes (a destroyed block, an opened door) live in runtime state and never
  edit the shared scene resource.
- A room change is one explicit operation with defined teardown, setup and activation points, carrying across what
  must carry across. Swapping scenes is not that operation by itself, and loading must not let extra updates run
  while it waits.
- The engine never assumes this game's content: no fixed number of rooms, areas, enemies or items, and no list of
  them, in engine code. A room, enemy or item someone adds or changes works without touching the engine.
- A room that differs by what has happened is still one scene: placed things have a "present when" condition and
  the room's settings have versions (type system, section 5).
- How the rooms join, what lies where and where each room lies on the maps is the game's `WorldLayout`, of which the
  scenes are the template (type system, "The world's layout"). Play asks the layout where an exit leads, what an item
  is and which map a room is drawn on, never the scene, so
  that one game's world can be put together otherwise than another's while every room stays one scene. Whatever a
  passage needs of the exit it arrives at before that room is made is the exit's own, read from the world's index;
  an exit says nothing of the room on its far side.

**Why, and extending it.** A room scene is where the owner and anyone else will spend their time in the editor, so
it should read as the room: open it and see what is there. Hence one scene per room, real nodes for placed things,
and runtime state kept out of the scene. Anything new that belongs to a room is a node placed in it or a setting on
it; anything that changes while playing lives in the room's runtime state and is lost when the room is left unless
it is remembered.

## Input

- Held buttons and presses are kept until the update that samples them, so a tap between two updates is not lost.
- Input is sampled once per update. A rendered frame may contain several updates or none; rendering never consumes
  or duplicates a press.
- The pointer is part of an update's input (`GameInput.Pointer`, #4627): the pixel of the display it stands in, whether
  it moved to another since the update before, whether it was pressed, whether it asked to go back, and its wheel's
  steps. A mouse drives it first, and a touch screen's taps come to it from the device source, below; touch controls are built on it too (#4814). Nothing reads a mouse or a touch but the device source
  (`DeviceInputSource`); everything else reads the pointer, so a recording plays it as a player does.
- What the pointer is over is found from the layout that draws it: the item that lays a choice out says which choice
  stands at the pointer, the pointer being carried into the item's own coordinates through every transform between
  the display and it (`Pointer.On`). No layout is copied for the pointer.
- A menu's choice the pointer moves onto is marked as moving onto it with the buttons marks it, through the same move,
  with its cursor, its look and its sound; a press on a choice marks it and takes it, as confirming it does
  (`Pointer.Asks`). A pointer at rest asks nothing, so it never takes a choice back from the buttons. Asking to go back
  is cancel's (`GameInput.AsksBack`).
- The fingers on a touch screen are part of an update's input too (`GameInput.Touches`, #4814): the pixel of the
  display each stands in, and one that touched and let go between two updates is still given once. Recordings write
  them as they change.
- The controls on the screen over play are `ScreenControl`s laid out by the HUD: each holds actions while a finger is
  on it, and for the update the pointer is pressed on it, each newly pressed as a button's are; play is then played
  with them (`GameHud.WithControlsHeld`). An action held only so is given by no button. The HUD's own parts are the
  simplest (`AreaControl`); the controls laid over play on a touch screen are this game's (`TouchOverlay`). A control's
  actions are asked for each time it is read, so they can follow play: MODERN's SHOT uses what is in Samus's hand as
  an item's own button does (`ControlStyle.UsedBy`), the X-ray scope by the run it is held by, which MODERN has no
  button for (#4858).
- A finger is the pointer's too (#4836-#4838, #4844): let go soon and hardly moved, a tap, which presses where it let go
  (`Pointer.Tapped`); as it moves, a swipe a step the way it has moved most each time it has moved a step's length, an
  update at a time (`Pointer.Swiped`), which asks for the menus' direction that way (`GameInput.WasAsked`, which the menus
  read their directions by), so the selection moves with the finger. Each finger keeps its number while it stays down
  (`Touch`), and a control pushed from its middle keeps the finger that came onto it however far it slides off (#4846). Godot's own turning of touches into the
  mouse's clicks is off, as a click the moment a finger touched would take what a swipe is begun on. A held finger is
  neither, and counts as a button held where a screen asks for one, as the intro's hold to skip does.
- A choice taken by a tap flashes (`TapFlash`), and the menu takes it once the flash has played (`TapTake`), so the
  player sees what they tapped before the menu acts; a click takes at once and does not flash.
- Play the player does not play, a demo, shows no controls on the screen (`PlayingMode.PlayerPlays`,
  `GameHud.ShowsControls`).
- With the touch controls shown, a fresh jump as Samus spins toward a wall within reach jumps off it, turned from it,
  with no press of the way away to ready the spin (#4853): too hard on a touch screen. For 300 ms after, the
  way away is held for her in place of whatever is held across (#4854), in the input she plays by
  (`Samus.HeldAwayIn`, from `InputOfPlay`), so a thumb still toward the wall does not steer her back into it. Not
  while play is held to the cartridge's, and with the touch controls off the wall jump is the cartridge's alone.
- Turning to face a way without moving is an action of its own (`GameAction.FaceLeft`, `FaceRight`, read as
  `Player.FaceAsked`): standing or crouched, the player turns as a tap of that way turns them, and does not walk.
- The system's arrow hides as a controller's button is pressed, and shows again as the mouse moves.

## Audio

- What the game asks to be played, and when, is decided inside the update. Device latency, mute and device failure
  never change gameplay.
- A buffer the game reuses is copied or handed over before it is queued for playback.
- Gameplay asks `SoundRequests` for a rumble as it asks for a sound, felt in the player's hands as an explosion is heard
  (`Rumble`): felt only, never read by play. `SoundRequests` decides which is felt, and the game loop has the source of the
  player's actions feel each that starts (`IInputSource.Feel`): the player's controller or handheld, and never a recording;
  and none while the game has rumbles off (`GameDefinition.FeelsRumbles`; this game's HAPTICS, on by default).
- Gameplay asks `SoundRequests` by name; the session's `ISoundFlow` decides whether each request is let in and on
  which update it starts; the `AudioDirector`, a child of the game loop that runs after it, takes what started
  each update and plays `<sound folder>/<name>.ogg`, an Ogg Vorbis file, and follows the music playing and the sound
  effects heard in it, a sound played with the music at the sounds' volume, looping or not as the flow says
  (`ISoundFlow.MusicLoops`, `ContentLibrary.LoadMusic`), never as the music's file does (#4781). A name with
  no file is an error, not silence. A sound with layers numbered beside it (`<name>.1.ogg`, `<name>.2.ogg`, ...) is played as all of
  them together, each looping on its own (`ContentLibrary.LoadSound`, an `AudioStreamSynchronized`): a sound of the
  cartridge's that goes on and on is its channels, each with its own loop, never one run through every channel's loop at
  once, which lasts minutes and took the most of making the assets on a handheld. A sound that shares layers with
  another is a list of its layers' files in place of its own file (`<name>.layers.json`), so a layer several sounds
  play is kept once: this game's versions of a sound for a set of music list the layers the set leaves as they were.
- A sound may be asked for from something in the room (`ISoundSource`: an enemy, a shot, an effect, a pickup, remains,
  a room object, a block breaking), which goes with it to the sound started and is read by nothing of play. Where the
  game hears sounds by place (`GameDefinition.PlacesSounds`; this game's STEREO), the `AudioDirector` pans each channel
  every update toward where its maker stands across the part of the room on the display, its edge all the way to that
  side, following it while it stays in the room the sound was asked for in. Each channel of the players has a bus of its
  own with a panner on it; a recording's mix pans by the same arithmetic (`StereoPan`). A sound of no one place (the
  player's, the menus', the room's own, the music's sound effects) is heard as it is.
- What waits to be heard is game state where the game reads it. This game's flow is the cartridge's
  (`CartridgeSounds`, in the compatibility layer): an update opens with the music's turn, the mode plays it, and it
  closes with the sounds' turns and the sound program's clock. The flow is the game's (`GameDefinition.CreateSoundFlow`); the engine has none of its own.
  The sound program the flow's libraries wait on is given to the flow (`ISoundProgram`): when it answers is the
  timing of the hardware it ran on. The game's own answers by the program's clock (`SoundProgramClock`); the host
  of a recorded movie gives one that answers when the recording's did (`MovieGame`, with the movie check). The
  time a set of music takes to load is given to the flow the same way (`IMusicLoadTime`) and passes on the
  session's clock with no update played (`GameClock.Pass`): none in the game, the console's in a recorded movie.

## Presentation

- **Position.** Gameplay positions are exact and authoritative. They are projected into Godot coordinates for
  display and nothing reads the displayed position back.
- **What is shown.** The picture shows the state as it stood at the end of an update. Repainting, resizing or
  attaching a view never advances the game.
- **Effects.** Layer priority, colour blending, windows, per-line distortion and the rotating floor are done with
  Godot shaders and layers that implement what the effect needs. Plain sprite stacking is used only where it gives
  the right picture.
- **Pixels.** Textures are sampled unfiltered, with atlas padding where needed. Nothing is scaled down.
- **Shaders before play.** Godot compiles a shader, in each of the ways it is drawn, the first time it is drawn,
  and a frame that compiled one was held up. So the game draws every shader it uses once, out of sight, before play
  (`ShaderSetup`, #4951), showing how far it has come as a bar, once the renderer is settled and before the session
  begins, outside its updates. Godot and the driver keep what they compile, so it is done again only when what was
  compiled is not what is used: when the shaders' version, Godot's version, the renderer, the graphics card or its
  driver has changed. The build works out what the shaders are: the source generator `core/Rebirth.Shaders.Generator`
  writes into `ShaderSetup` every shader the game's code holds (a string constant whose text begins `shader_type`,
  however it is put together from other constants; a static read-only interpolated string of constants; a constant
  given to a `Shader` as its code), every 3D material its code makes with an initializer, and a hash of them all
  and of `ShaderSetup`'s own source as their version. Extending it: a shader the game uses is written from
  constants, so the build sees it; a shader put together as the game runs is one the build cannot see, and is
  written as one constant for each of its forms instead (`Recolouring`, `FieldBeam`). Only a whole shader begins
  `shader_type`: a part of one that others are put together from begins after that line, or the build takes the part
  for a shader of its own. A 3D material's settings that
  decide its shader are constants in its initializer; the build fails on one that is not. Godot's 2D material
  (`CanvasItemMaterial`) is drawn in every blend and way of lighting, so it needs nothing. A shader of a new kind
  (not 2D or 3D), or a new way of drawing (a new environment for the 3D scenes, say), is added to `ShaderSetup`'s
  scenes, which changes its version and has every player's game draw them again. A graphics driver that crashes
  drawing one takes the program with it, so before each is drawn what is known of it is kept on disk (`ShaderCrash`,
  #4970), and the next start shows it, for the player to send, and writes it to the log with what the system says of the
  end (`ShaderCrashScreen`, `LastExit`); CONTINUE takes it away and draws the shaders again, never skips them, so that a
  report left behind can never keep a player out.
- **The light's fields.** The light on a room's rock and in its open air is not worked out by Godot's lights
  (`LightFields`, #4737, #4892): Godot works a light out again for every lit item at every pixel of the display,
  and the rock's layers and the air, each lit whole by every light, were the dearest things a room drew. The room's
  things, the rim of what is drawn in front and the air over the tiles in front are still lit by Godot. The fields
  are the same for every room and name no room, liquid or kind of light:
  - Once a frame, after everything else of the frame has run, every light is drawn as rectangles added on
    (`FieldLight`, `FieldBeam`) into pictures a quarter of the display's size each way, sized from the display and
    never from the game's own pixel, that hold more than 8 bits a colour: the light as it is for the air, and for
    the rock how much of it stands over each pixel and which way it comes from. The rock (`TerrainLight`) and the
    air (`AirLight`) read them where they are drawn, between their pixels, and work out no light of their own.
  - A light is in a field by its own bits (`RangeItemCullMask`), as Godot would have handed it to what reads the
    field, with no count capped. A light the fields cannot draw throws where it is found.
  - A field that holds no light is drawn once more, empty, and then not at all; with ENABLE LIGHTS off none holds any.
  - A light's shadows are Godot's own, read from the light (`ShadowEnabled`, `ShadowItemCullMask`, `ShadowColor`,
    `ShadowFilter`, `ShadowFilterSmooth`) and made from the same outlines Godot casts from: whatever makes an
    occluder tells its outline as numbers (`ShadowOutlines`; the terrain's `TerrainShadows`, a thing's
    `BlocksLight`), and an occluder made any other way throws as it joins the game. A light's row of shadow
    distances is made on the CPU as Godot makes its own on the GPU (`ShadowRow`), once for all its rectangles, and
    again only when the light or what casts within its reach stands elsewhere or has changed.
  - Nothing is read back from the GPU. A light adds smoothly from pixel to pixel, so the picture is close to
    Godot's and not the same: a shadow's edge is softer by the fields' pixel, and where more than 15 lights reach
    one view, Godot's picture leaves lights out and the fields do not.

### The display

- The display is the standard screen and whatever more the window shows beside it (Project settings). Every
  screen is laid out on the standard screen: screens are drawn on `ScreenLayer`s, which follow the host's
  placing of the standard screen in the display's middle, and a backdrop that is to fill the display is a
  `ScreenCover`. A fade of the whole screen is a plain layer that covers the window.
- The camera is play's: what wakes, what leaves the view and how the view scrolls are decided by it, at the
  standard screen's size. What the display shows of the room is the `ShownView`'s, which follows the camera and
  never moves it. It shows the room about the camera's view, kept to the room and to the screens open to the
  view, aligned to their edges where it cannot be centred, and no further across than the camera could ever show
  from where the player can now get (`ViewReach`), so a wall not yet broken hides what lies behind it as it does on
  the cartridge. Nothing of a room is drawn past its edges: tiles and
  what stands in a room never lie there, and what lies behind it (`Backdrop`) and what is laid over it
  (`OverlayEffect`, as the Ceres escape's red haze) are each cut at the edges of the room's area where they are
  drawn. A room's liquid, and the look drawn in its place, is the one exception: its level fills all the display
  shows (`Room.LiquidArea`), past the room's edges too, as the owner's report of lava stopping short of a wide view
  asked (#4505). The room's area is its terrain and whatever its turning floors cover as they are turned: the Ceres shaft is
  a plane far wider than its terrain, and its haze covers all of it. Where nothing is drawn the display is black,
  the project's clear colour. Nothing is laid over the display to hide part of it:
  where something would be seen that the cartridge never showed, the fix is made where that thing is (the gunship
  of the descent to Zebes is hidden until it flies). Where the room is shown placed against the screen, it is
  placed from the `ShownView`'s corner
  (`CornerOf`), never from the camera's. What scrolls more slowly than the room (backdrops, overlays) scrolls by
  that corner too, so that where the display stands still nothing of the room moves.
- What lies beyond the camera's view is shown as it is: an enemy there that the camera has not woken takes no turn,
  as on the cartridge, but plays the timeline it shows for the look alone (`Enemy.AnimateOutOfTurn`), so it is not
  seen pinned in one picture; its own timeline stands, and nothing of play changes.

**Why, and extending it.** Play has to be the same in every window, so the window can never decide what play
sees; the display is a second view laid over the first, and only ever shows more. For anything new that is drawn
against the screen, ask which view it belongs to: if play reads it, it is the camera's; if it is only seen, it is
placed from the `ShownView` and fills the display, not the standard screen.

### Animation

- An animation whose timing matters to play is a `FrameTimeline`, stepped by its owner through a `TimelinePlayer`
  once per update. Each step names the picture to show by its path in the assets tree; `ActorVisual` shows it.
- Godot's `AnimationPlayer` and `SpriteFrames` are used only for motion that is purely for show, and never hold a
  direct reference to an asset file (type system, "Assets").
- Every frame of an actor shares one origin. Frames are not centred independently.
- Gameplay timing never lives in Godot's animation. Damage, spawning, sounds and death completion are not driven by
  animation-finished signals or method tracks. Gameplay picks the frame to show.
- Where colours change independently of shape (suit changes, flashes, glows), use a shader over the artwork, not a
  baked copy per colour, unless the copies cover every case.
- A meaningful blank frame keeps its identity and duration. Missing artwork is an error, never a silent blank.
- No node per tile, and no baking of every possible combination of parts.
- Assets never ship with the exported project. They are loaded from the installed assets folder, through
  `ContentLibrary` only: a folder named `assets` beside the exported game's executable, or on Android in the
  game's own folder of the device's storage (`ContentLibrary.InstalledFolder`). An exported game that finds none
  has them made first, as its definition says (`GameDefinition.AssetsMaker`, which every game gives):
  `AssetsSetup` opens the system's file chooser at once for the file they are made from, keeps it, has the maker
  make them, showing how far it has come, and then lets the game begin. It does the same, without asking, when the
  assets there were made by another version of the maker, so a new version of the game never plays on an old one's
  assets. What the setup says, on its screen and in the launcher's setup step, is the maker's words
  (`AssetsMaker.Words`, under the names `Engine.Content.SetupWords` gives, #4834): the setup shows them before there
  are any assets to read words from, so the maker gives them, in the language the player has chosen, or before they
  have, in the one whose `locale` is nearest the device's. This game's makers share those words, which the extractor
  gives in every language it makes (`--setup-words`), and how the extractor's counts are shown
  (`Game.ExtractorAssets`): its Android build makes them on the device from the ROM the player chooses
  (`Game.RomAssets`); its Windows and Linux builds have the extractor's program shipped beside them make them
  (`Game.ExtractorProgramAssets`), and carry nothing of the extractor itself. Every exported game is compiled ahead of
  time to native code (`Engine.csproj`), Android's as Godot's linux-bionic export, so the making there runs as fast as the
  device allows, and is built without the checks and tools, which run in the editor's builds alone (#4778, #4865). A picture is stored once, with every
  flip and rotation of it, in a file named by an id of what it shows, whatever names show it; the names, each with its
  file's id and the turn that makes what it shows from the file, are one file at the root (`pictures.json`), which the
  game reads whole as its first library is made and asks every picture through, reading the file turned as the name
  shows it (`Engine.Content.PictureNames`, `Engine.Content.PictureTurn`, #4749). Where the extractor is worked on (`godot/assets.ps1`), a picture drawn again
  by a name already drawn fails the making with an error naming every one (#1635, #4749): whatever shows a picture
  again names it; the games make theirs without that check, which is spared them for speed. What both ways of making them
  share, the file kept to make them from, the version made and the making, is `Engine.Core.InstalledAssets`. Started
  with `--prepare` (and the file in `--source=`), as RecompLauncher's setup step runs it, the exported game makes its
  assets without a window, printing the launcher's lines, and ends (`Engine.Core.AssetsPreparation`, #4672); a
  maker given a file it cannot make them from says so (`Engine.Content.WrongSourceException`), and the file is not
  kept. Started with `--assets=<folder>` (after `--` from the editor or Godot's command line), the game, the editor
  build and the capture scenes read their assets from that folder in place of the project's or the installed one
  (`ContentLibrary.FolderArgument`, `ContentLibrary.ProjectFolder`), so assets made from another ROM, or edited, are
  tried without being copied over those; an exported game makes nothing into a folder named so, and a folder that is
  not there fails the start.
- Mods (#4860) are archives of files laid out as the assets are, with a manifest (`mod.json`), installed into the
  game's own folder (`mods`, beside `assets`, `Engine.Content.InstalledMods`, `PlayerFiles.PathWithGame`), never into
  the assets, which updates make again, each copy of the game with its own; they are
  found, installed, switched, ordered, updated and uninstalled only through the title's MODS page
  (`Game.Menus.ModsMode`): from a file, or from a GitHub repository's `Mods` folder, the project's own always among them
  and the player's added, each file checked against the git hash GitHub gives of it (`Game.Menus.ModRepository`,
  `GitHub`); a repository's version manifest gives each version of a mod the game versions it is made for, a range as
  NuGet writes one (`NuGetVersion`, `VersionRange`), and a mod is offered at its newest version for the running game. The
  folders of the mods switched on are laid over the assets, the first over the rest (`ContentLibrary.LayOver`): a file
  is read from the first that holds it; a data file key by key, the first to give a key giving its value, a key none
  gives the assets', and a key given as `null` null (`Rebirth.Json.JsonLayers`, the owner's ruling: "a missing key
  cascades. An explicit null is returned as null"). Every reader gets this through the library, with nothing of its
  own. The tree, with the folders laid over it, is flattened whole as the library is made and again as other folders
  are laid (`Engine.Content.AssetTree`, #4883): the one file every path reads, and every data file's values laid key by
  key, are worked out then and held, and nothing is looked for on the disk to know what a path reads while the game
  runs; a library reads the tree as it was when made. The session lays them before anything is read (`GameSession.LayMods`), and again whenever the mods or TAS SYNC
  change (`ShownSettings.Apply`); while play is held to the game's own, what changes play is not laid: a mod's
  own files, and each of its options, are judged apart, and a part with any file the game does not name as look or sound
  alone (`GameDefinition.IsLookOrSound`) is left out. A check, a recording played and a capture play
  with no mods (`InstalledMods.None`). Music packs (`music/<piece>.pcm`, `.wav`), RetroArch shader packs
  (`filters/`), Samus's sprite sets and languages are mods, each reached that way and no other: a SpriteSomething
  sheet imported on the MODS page is made into a sprite set's mod (`SamusSpriteImport`), and a RetroArch shader
  pack's zip as it is downloaded, with no manifest, or a single shader file, into a mod of its own (`ShaderImport`,
  #4884, #4885), and an MSU-1 music pack, as a zip or a folder of numbered tracks, into one whose tracks lie under the
  pieces' names (`MusicPackImport`, #4873). A mod the
  game makes is named for what it was made of (`InstalledMods.MadeManifest`).
- What a player would take with the game is kept with it: the saves, the mods and the options (`saves`, `mods`,
  `options.json`) lie in the game's own folder, beside `assets` (`ContentLibrary.GameFolder`), each copy of the game with
  its own, so that the folder moved or copied takes them along (#4860, #4791). Where earlier versions kept them on the
  device the game takes them in as it starts (`PlayerFiles.TakeIntoGame`): the saves and the mods in place of any there,
  the options where it has none. What is the device's alone (recordings, the tester's assists, the filters the device
  cannot draw, Godot's logs and compiled shaders) stays in Godot's user folder. Both are named in one place
  (`Engine.Core.PlayerFiles`): a new kind of the player's file is put with the game through `PathWithGame` or on the
  device through `PathOf`, never by `user://`. Started by RecompLauncher, which names a data folder in
  `RECOMPLAUNCHER_DATA` and moves, backs up and uninstalls the game with it (#4669), the game keeps all of it there and
  nothing beside itself (#4971). The renderer's file is not the player's but Godot's, made from the player's RENDERER,
  which is kept with the options: Godot reads its renderer as it starts, before the game runs, from the settings beside
  the program (`override.cfg`), where the game writes the ones that choose it and leaves any others as they are
  (`Renderer.StartWith`).
  What the launcher needs from a release is in `godot/recomplauncher.json`, which the release puts at the top of
  the Windows zip: how it starts the game, the ROM it asks the player for and the setup step it runs with it, and
  the settings of the options file it shows on the game's page (#4672). A setting there writes its key in the options
  file's `Settings` as text, quoted, as the game keeps every setting.

**Why, and extending it.** Presentation follows the game and never leads it: the game must play identically with
the screen off. So everything shown is derived from gameplay state at the end of an update, and nothing shown is
read back. For any new visual, ask whether removing it would change what happens. If it would, part of it is
gameplay and that part belongs in the update, with only the look left here. Use Godot's own rendering features
freely for the look; they are only off limits as a clock or as a source of gameplay facts.

## Project settings

- The game is laid out on a standard screen of 256 by 224, the project's viewport size, and is scaled up to the
  window by whole multiples only. Nothing is scaled down. The window may be any shape: it is scaled by the
  largest whole multiple at which the standard screen fits whole, so the window's short side always shows all of
  it, and each side shows as much more as the window has room for at that scale (`GameLoop.ScreenFor`): the long
  side a good deal more, the short side the few rows or columns a whole multiple leaves over. Filling the screen at the
  game's asking, it shows what a window of the size the player chose would, at the largest whole scale the screen holds,
  the rest of the screen padded (`GameLoop.FitScreen`). The standard screen
  stands in the display's middle; this game's HUD keeps to the display's top. The camera sees the standard screen's size whatever the display's, so play is the same in
  every window; the room in play shows more of itself about the camera's view (Presentation, "The display").
- Textures are unfiltered.
- Godot's physics rate is sixty per second; that tick is the game's update.
- Godot's generated `.godot/` and `android/` folders, the engine fetched for exports (`.rebirth-engine/`), `assets/`, and
  what the game writes beside itself when run (saves, mods, options, diagnostics) are git-ignored. Everything else in
  `godot/` is committed.
- The project was created on Godot 4.7.2 (.NET build) and targets .NET 10, the newest of each when it was made. It
  uses Godot's Compatibility renderer, which is all a pixel game of flat images needs. On a computer the game may be
  drawn with another (`Engine.Core.Renderer`): the player's RENDERER chooses OpenGL, Direct3D 11 through ANGLE, Vulkan
  or Direct3D 12 on Windows, OpenGL or Vulkan on Linux, or AUTO, the computer's own, which is Vulkan on Windows with an
  AMD graphics card, whose OpenGL driver stalls as it compiles, and Godot's choice elsewhere. Vulkan and Direct3D 12 run
  Godot's Forward+ renderer; what the game draws looks the same on each, and a look made for one is made for all: a
  colour given to a 3D material by its vertices is given as sRGB (`VertexColorIsSrgb`), as the Compatibility renderer
  takes it, where Forward+ would take it as linear and draw it paler. Godot picks its renderer as it starts, before any
  of the game runs, so the choice is written in a file of Godot's settings that it reads then, and the game started
  with another than one newly chosen starts again at once with it. One chosen in the menu, on the Display page that
  GRAPHICS opens, is used from the next start: the page says so, and its RESTART starts the game again at once.
- The project, the C# assembly Godot loads and its root namespace are all named `Engine`. Inside that namespace Godot's own
  `Engine` and `Input` classes are written `Godot.Engine` and `Godot.Input`.
- The game to run is named by the project setting `engine/game_definition`. With none set, the program prints the
  error and exits with a failing code.

## Building and checking

- The Godot project is built and run from the command line without opening the editor. `godot/build.ps1` builds it
  and `godot/check.ps1` builds it and then runs its checks; they are the only way the agent builds or checks.
  The glitch checks' fixtures come through Git LFS, which a clone skips; the README says how to fetch them.
  `build.ps1` builds nothing when the project file and every source under `engine/`, `game/` and `core/` are as they were
  when the last build began: a check or a movie on unchanged code starts at once.
- The build also fails on what compiles and still cannot load in the editor (`godot/check-editor-types.ps1`, run by
  `build.ps1`): a class made in the editor (`[Tool]`) whose exported property is of a script type that is not made
  there. The editor hands such a property a placeholder it cannot take and reports an invalid cast. The owner's rule:
  "These errors shouldn't be possible in the editor, and should be caught by whatever \"build\" script you're using."
  A script type held by a `[Tool]` class is marked `[Tool]` as well.
- The scripts find Godot through the `GODOT4_BIN` environment variable, set at user scope to the Godot .NET
  executable (the main one, not the `_console` launcher, which fails when its path contains a space).
- Checks run with `--headless`: no window opens and nothing is drawn, so running them does not use the graphics
  card.
- A check is a public, parameterless method marked `[Check]`, on a class under `engine/tests/` or `game/tests/` in
  the folder mirroring what it checks. The one test-runner scene finds every such method, runs each on a fresh
  instance, prints every failure in full and exits with a failing code if any failed. `check.ps1` followed by names
  runs only the checks whose class or method name contains one of them. No third-party test framework.
- `check.ps1` shares the checks among as many runner processes as half the machine's processors, side by side at idle
  priority (`--shard=index/count`, `CheckShard`), and merges what they report: a check passes when every process that
  ran it says so. A check runs whole in one process, in turn, unless it plays many cases and says so
  (`[Check(SplitsCases = true)]`): then every process runs it and plays the cases `CheckShard.Takes` gives it, as the
  glitch checks' capture runner does; one that says so and never asks fails. Cases restarted one after another in one
  play are played together by one process (`CheckShard.TakesWhole`). A game started many times in one process checks
  its rooms' remembered names once for a content library (`GameDefinition.CheckRememberedNames`).
- Engine checks use only the engine's own stand-in content, so they pass with `game/` and `assets/` deleted.
  The stand-ins are in `engine/tests/`: `StandInRoom` (terrain, collision and a mover), `StandInWorld` (a session,
  a player and one room, stepped directly), `StandInGame` (two rooms played through the loop and the engine's
  modes), and `TempAssets` (a throwaway assets folder the check writes its own files into).
- The checks' objects are not in the scene tree. The few things that work only inside it, such as playing sound,
  are put under `TestRunner.Stage` for the length of the check.
- What needs a window is not checked this way: drawing, the device input source, and the editor opening the project. How
  something is drawn is looked at in pictures the capture scene takes of the game (`game/tests/fx_shots.tscn`).
- A check builds the smallest scene that shows the behaviour and asserts what the player would observe. It does not
  assert internal fields, and nothing is made public for it.
- A failure anywhere prints the full error and ends the process with a failing exit code. No dialogs, in the game
  or in the checks.

**Why, and extending it.** Checks exist to confirm the thing just built does what it should, as a player would see
it, and to keep the engine provably free of the game. They are not a way to hunt for problems and not a measure of
internal shape. A new check asks one question about observable behaviour with the least content that can show it.
An engine check that needs something from `game/` to pass means either the check or the engine has a piece of
Super Metroid in it.

## Build order

The game was built in this order, and what is added to it goes by the same reasoning. Each stage's types are in [the type system](godot-types.md).

1. Remove the old-code instructions from AGENTS.md (#2579).
2. **Foundation:** the project and its settings, the build and check scripts, the shared values, `ContentLibrary`,
   `InputSampler`, `GameDefinition`, `GameSession` and `GameLoop`.
3. **Two proofs.** Nothing below starts until both work.
   - The collision prototype (see Collision).
   - Values from files: one stand-in enemy whose health and speed come from a text file, shown read-only in the
     inspector when it is clicked in a room, not written into the scene when the scene is saved, loaded the same
     way by an exported build, and editable and saved when no file is named. If Godot cannot do all of that with
     one mechanism, stop and bring what failed to the owner.
4. **The player:** the engine's `Player` controller, its standard states, `Inventory` and `Weapons`, then Samus on
   top of it, in a test room.
5. **Rooms:** `Terrain` and blocks, `Room` setup and teardown, exits, barriers and the room transition, the camera
   and its zones, liquids, room effects, backdrops; then this game's rooms.
6. **Room objects:** every engine kind, then this game's use of each.
7. **Enemies:** the engine's `Enemy`, `Projectile`, `Pickup` and `Effect`, then every enemy of this game.
8. **Bosses:** every boss, its encounter and its room's sequence.
9. **Screens:** the engine's message box, map view, saving and options, then this game's HUD, pause screen and menus.
10. **Cinematics and the rest:** title and demos, intro, Ceres, the escape, ending and credits.
11. **Export** for Windows, Linux and Android.

In every stage the engine part is built first, checked with stand-in content, and only then used by the game part.
If building a thing of this game shows the engine is missing something any game would want, the engine gets it
first.

Each asset format is defined, and documented beside `ContentLibrary`, in the stage that first needs it, and the
asset extractor is changed to write it in that same stage. That is the one place work on the game touches the old
code: the extractor's output, and whatever small change lets the extractor read a value it needs.
The extractor reads the old code's definitions, and of the old code only what it reaches is kept; the rest went
with the Classic game (the manifesto's section 1). A value typed where it could have been read from the old code is
not a defect, so long as it is right. The room generator (`tools/godot-rooms`) does not read the old code: what it
took from the old room definitions is kept in `legacy-definitions.json` beside it, as they read when it was frozen
(#4764), as `tools/movie-trace/cartridge-tables.json` keeps the cartridge's tables. Of the old code, the text checks
beside it read the names of its sounds, music and messages, and its constants (`check_value_kinds.py`).

Sound is added with each stage's things; `SoundRequests` and `AudioDirector` are built in stage 4.

**Why, and extending it.** The order is: prove the risky ideas, then build each engine system before the game
things that use it, working outward from the player. That way every piece of Super Metroid lands on an engine part
that already works with stand-in content, and the engine never gets shaped around one enemy's needs. Stages can be
split into as many tickets as the work needs. Within a stage, order by dependency and do the general thing before
the particular. If a later stage shows an earlier engine part was wrong, fix the engine part; do not work around
it in the game.

## Working a slice

1. **Learn it.** From the old code and the references, write down what the slice does as the player experiences
   it: behaviours, numbers, timings, quirks.
2. **Design it.** Describe the scenes, nodes, states, colliders and resources. Check it against the manifesto's
   test and this document. If it mirrors the old code's class list or object count, redesign.
3. **Build it** from that design, not from the old code's files.
4. **Confirm it** with a focused check of what the slice does, and, where it touches play, with the recorded movies
   that reach it (Checking parity).
5. **Report** what the slice does, how it is built, each original structure that was not carried over, and each
   quirk kept and where it lives. Anything the slice still does differently from the old game is not part of a
   finished slice: each such difference gets its own ticket.

## Checking parity

The recorded movies are played through the game from their inputs (`godot/movie.ps1`) and compared with the cartridge on
observable results, update by update ([SMV gameplay parity](smv-gameplay-parity.md)). The owner opened testing with them
on 2026-11-27: "All movies need to pass and these are the movies by which we judge that the rule #1 parity is
maintained". A mismatch is investigated from the observable that differs; the fix is
in the new design, not a step back toward the original's structure.

## Open decisions

The manifesto's section 7 lists what the owner has not decided. Do not settle any of it in a ticket or in code.
