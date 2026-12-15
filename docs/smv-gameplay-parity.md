# SMV gameplay parity without hardware lag

The project targets functionally exact cartridge gameplay while eliminating SNES
hardware lag. The game's smoothness is a valued improvement. This policy applies to
every recording, present and future.

## Scope

This document describes how a recorded movie becomes the trace the game is played against
(`godot/movie.ps1`). The game is checked against it on observable results
([v1.0.0 manifesto](v1.0.0-manifesto.md), section 4): the cartridge memory a trace records is the
oracle's side, read to know what the cartridge did.

## Acceptance criterion for every movie

The task for a supplied movie is to play the entire recording through the game
without gameplay desynchronization, excluding hardware lag. That end-to-end replay
is the game-logic check.

Run from one initial state import with the recorded, update-aligned inputs and
read-only native comparisons through the movie's end. Diagnose and fix actual
replay divergences. Once the complete replay passes, the requested movie task is
complete; do not expand it into an exhaustive inventory of internal fields,
rendering/pixel/OAM/palette/audio parity, unrelated behaviors, or whole-game
coverage. Those are separate tasks only when requested. Existing additional
checks may remain, but missing additional coverage is not a completion blocker.
Do not claim that passing a movie proves every possible gameplay path.

## Units of comparison

An SMV video-frame count is not a gameplay-update count. A native update can span
multiple video refreshes, and a coroutine can deliberately wait for another NMI.
Neither repeated inputs nor unchanged positions prove that a frame is disposable.

Compare the complete ordered sequence of gameplay updates and the inputs actually
consumed by those updates. Preserve authored timers, animation progression,
intentional waits, button presses/releases, and state transitions. Do not require
matching hardware-dependent rendering/CPU stalls or elapsed wall-clock time. This
policy does not permit injecting later reference state to repair a diverged replay.

## Converter contract

A reusable SMV converter is the diagnostic tool. Its output is a separate
replay, not a replacement for the original SMV or a promise that a shortened SMV
will replay identically in a SNES emulator.

The converter must:

1. Verify and retain the original SMV and ROM identities and emulator/capture
   revision. Never rewrite the source movie.
2. Obtain an instrumented native trace of completed updates and actual input
   consumption, including input reads during nested transition/pause coroutines.
   Video-boundary WRAM captures alone are insufficient when the CPU is partway
   through a routine.
3. Map each replay update to its original SMV frame or frame interval. Retain
   meaningful NMI waits. Exclude only evidenced hardware stalls; do not delete
   samples simply because their buttons or screen contents repeat.
4. Preserve held inputs and press/release semantics. If a single controller mask
   per game update cannot represent the native consumption sequence, report that
   mismatch and extend the replay format rather than silently dropping events.
5. Emit a reproducible conversion manifest with input hashes, source coverage,
   update count, timing classification, and the source-to-update map. Refuse
   unsupported or ambiguous trace boundaries instead of guessing.
6. Initialize the game once from the movie's starting state, then run production
   gameplay using only the converted input events. Expected native state remains
   read-only comparison data.
7. Compare gameplay progression through the recording's end. Record the first
   divergence with both source video-frame and game-update identifiers. A partial
   replay is insufficient; exhaustive internal-state coverage is not required.

The native trace and the comparison ranges are the oracle side of this contract.
They may name native addresses and routines, because their job is to read what
the cartridge did; nothing in the simulation learns those addresses from them.

## Conversion rules the manifest models

Each rule below was established from native evidence for a specific movie and
applies to every movie whose trace exhibits the same shape. A manifest version
records which rules a conversion applied; a later version never silently changes
an earlier rule's meaning.

- **Boot prelude.** Native `Boot` shows the logo with NMI enabled, then
  `CommonBootSection` clears bank $7E (including `$05B6` and held input) before
  `MainGameLoop`. Accepted NMIs before the first main-loop dispatch are folded
  (`initialRecord`), and the first retained update must see its press edge from
  an empty latch.
- **Held input in door music waits.** The music-wait upload consumes no input, but
  each of its NMIs latches the controller. The last such read is retained as
  `hardwareWaitLatch`, and the buttons newly pressed on the next update (`pressed`), which the game is played
  with, are checked against it.
- **Upload tails.** When `SendAPUData` returns late in a frame, the rest of the
  same dispatch's prologue (HDMA objects, layer blending, RNG) can overrun into one
  more accepted NMI before the door function runs. `$0617` is already clear, but no
  main-loop dispatch began, so this `apu-upload-tail-continuation` is the same
  upload stall and is excluded like the music-wait NMIs.
- **Message-box start.** Bank $85's box polls the joypad itself on lag frames, so
  its frames consume input inside one dispatch. The capture records
  `MessageBox_Routine` entry (`$85:8080`) as `messageBoxStartFrame`. When the
  dispatch's gameplay overran its own frame before the box opened, those lag
  frames read no controller and the replay starts the box's polling after them.
- **Message-box return.** The capture also records `MessageBox_Routine`'s common
  return (`$85:80BA`) as `messageBoxEndFrame` on the update in which the box
  closed. The game's box must close on that frame. A dispatch can run on past it:
  a save station's SRAM write overruns into a lag frame, so the frames between the
  return and the next controller read are that dispatch's hardware lag, not box
  frames.
- **Boot clear inside a dispatch.** `CommonBootSection`'s bank-$7E clear is
  modeled wherever it runs: a main-loop dispatch entered with game state and NMI
  counter both zero consumes the cleared latch. When the game-over menu jumps into
  that boot inside another dispatch's controller read, the post-boot dispatch is
  its own update without a checkpoint of its own (`expectedRecord` null on its
  predecessor).
- **Console reset.** Snes9x records the console's reset button as the controller
  word `$FFFF`. The reset vector reboots the cartridge, whose boot accepts NMIs that
  read the controller before `CommonBootSection` clears bank `$7E`, as at power-on.
  Those boot-prelude reads are excluded (`consoleResets` keeps their audit trail),
  and the first boot-cleared dispatch after the reset is marked `consoleReset`. Only
  SRAM survives the reset. The interrupted update's checkpoint is the boot's read,
  which precedes `CommonBootSection`, so like a power-on movie's first record it is
  read but not compared.
- **Snapshot starts.** A movie that starts from an embedded snapshot imports that
  snapshot once, and the replay then runs on converted input alone. What it does not carry is listed in
  `MovieStart.NotCarried`: shots in flight, what the enemies have launched, broken blocks, a door still under
  way, and where a pause's selector and map are. A snapshot with Samus in another state than standing at rest
  is refused.

## Replay trace storage

The native capture adapter writes a full capture: `updates.json` from the converter and
`update-boundaries.wram.gz`, whose records each hold the 128 KiB WRAM. Those streams run to
gigabytes, so full captures are never kept: the movie runs read a committed compact trace
instead, and a trace that needs refreshing is regenerated from its movie and the pinned ROM.

| Movie | Committed trace |
| --- | --- |
| Mother Brain glitch | `csharp/test-fixtures/replay-traces/mother-brain-glitch` |
| 13% Speed Booster | `csharp/test-fixtures/replay-traces/low-13-percent` |
| 100% | `csharp/test-fixtures/replay-traces/full-100-percent` |
| lowc (contributed) | `csharp/test-fixtures/replay-traces/lowc` |
| Grapple speed keep | `csharp/test-fixtures/replay-traces/grapple-speed-keep` |
| Green Brinstar floor clip | `csharp/test-fixtures/replay-traces/green-brinstar-floor-clip` |
| Ridley showcase | `csharp/test-fixtures/replay-traces/ridley` |

`pwsh -File godot/movie.ps1 NAME` plays one through the game.

`pwsh -File godot/android-movie.ps1 NAME -Device SERIAL` plays one on an Android device, on its own GPU
and runtime, as the game's Android package runs (#4815).
- **The package.** It builds the movie's own package from the `Android Movie` export preset, which is
  the `Android` preset but for its name, its package and a feature that starts it in the movie
  (`game/tests/movies/AndroidMovie.cs`). It is built with `RebirthMovieBuild=true`, which has
  `Engine.csproj` carry the movie's code. The command refuses to build if the two presets differ in
  anything else.
- **On the device.** The package installs beside the game, never over it. It is given the ROM, the
  trace and the movie's file, makes its assets as the game does, and plays the movie drawn, one update
  a frame.
- **Following it.** The command follows the device's log to the movie's end. It ends with the codes
  `movie.ps1` gives, or 2 on a crash, with the crash report's frames in the game's code named from the
  build's symbols.
- **What it keeps.** Everything goes in `godot/.godot/android-movie`. Neither the game's package nor
  the release workflow uses any of it.

Produce or refresh a trace with one command:

```text
pwsh -File tools/regenerate-replay-trace.ps1 -Movie MOVIE -Rom ROM -Name NAME -Capture CAPTURE_EXE
```

Build the compactor first, once: `pwsh -File tools/build.ps1 tools/replay-trace-compactor/ReplayTraceCompactor.csproj`.
A trace that does not begin with its movie also needs `-StartFrame`, the movie's frame it begins at (`startFrame` in its
`updates.json`): `grapple-speed-keep` begins at 323.

It runs the native capture (`CAPTURE_EXE` is the built adapter for the movie's format, see
`tools/smv-native-capture` and `tools/lsmv-native-capture`), the converter and the trace
compactor (`tools/replay-trace-compactor`, `ReplayTraceCompactor --compact`) in a temporary
directory, replaces `csharp/test-fixtures/replay-traces/NAME` with the compact trace, and only
then deletes the full capture. If a step fails it stops with that step's error and keeps the
capture for diagnosis; it never deletes on failure and sets no time limit.

The compactor selects the layout from the movie identity in `updates.json`, writes the trace,
then reads it back and compares every record's header and layout bytes with the full capture.
A compact trace holds:

- `updates.json.gz`: the converter's `updates.json`, byte for byte, gzip-compressed.
- `initial.wram.gz`: the record at `initialRecord` (source-frame and boundary-PC words, then
  the complete WRAM), so the one initial-state import still sees every byte.
- `expected.bin.gz`: every record in capture order, including hardware-wait records the
  replay skips and the terminal record. Each record is the two little-endian 32-bit header
  words followed by the layout's payload: its WRAM ranges in ascending address order, XORed
  with the previous record's payload (the first record with zeros). The layout is fixed;
  unchanged bytes are zero, so the stream compresses to what changed.
- `compact-manifest.json`: format `super-metroid-compact-replay-trace-v1`, the layout name,
  SHA-256 and payload size, the record count and initial record, the movie SHA-256, the
  source capture's `checkpointsSha256`, and each compact file's SHA-256.

`tools/replay-trace-compactor/layouts.json` is the single source of truth for the recorded
ranges: the `movie-desync` layout serves the playthrough movies, the `ridley-showcase` layout
the Ridley movie, each naming the movies it serves. `ReplayTraceCompactor --check-layouts
csharp/test-fixtures/replay-traces` checks every committed trace's layout hash against it, and
`tools/movie-trace/trace_layouts.py` writes the game's copy of the layouts
(`godot/game/tests/movies/TraceLayouts.Generated.cs`). Widening a comparison means extending
the catalog and regenerating the trace.

## Which movies pass

Whether a given movie currently passes, how many updates it retains, and what its last
divergence was are facts about a point in time. They belong in the ticket for that movie
and in the movie run's output, not here. Investigation notes from past divergences are in
the history of this file and in the tickets that fixed them.
