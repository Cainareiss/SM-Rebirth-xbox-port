# Native SMV update capture

This Windows console adapter instruments Snes9x 1.60 to produce the input-consumption
trace required by `../convert-smv-updates.py`. It does not alter the movie or ROM.
Keep the build directory, ROM and movies private. Full captures are never kept.

Use an ignored working directory, with copies of `capture.cpp` and `CMakeLists.txt`.
Clone Snes9x into `snes9x-160` at commit
`913b75d07c6e8d54e966e2c4a79d7c55428007df`, and zlib into `zlib` at tag `v1.3.1`.
Apply `instrument.py` to that Snes9x checkout, then configure/build with CMake and
Visual Studio C++ in Release mode. The adapter uses libretro's ordinary execution
loop and the original `S9xMovieOpen`; it does not shorten the movie.

Regenerate a committed trace with:

```text
pwsh -File tools/regenerate-replay-trace.ps1 -Movie MOVIE -Rom ROM -Name NAME -Capture ridley_capture.exe
```

The compactor is built first (`pwsh -File tools/build.ps1 tools/replay-trace-compactor/ReplayTraceCompactor.csproj`),
and a trace that does not begin with its movie needs `-StartFrame` too (`grapple-speed-keep`: 323).

It runs this adapter, `../convert-smv-updates.py` and the trace compactor
(`tools/replay-trace-compactor`) in a temporary directory, replaces `csharp/test-fixtures/replay-traces/NAME`, and deletes the
full capture once the compactor has verified the trace; a failed step keeps it for
diagnosis. The trace format and the per-movie `NAME` are described in
`docs/smv-gameplay-parity.md` under "Replay trace storage".

The adapter alone is `ridley_capture.exe ROM MOVIE OUTPUT_DIRECTORY SNAPSHOTS`, where
`SNAPSHOTS` is a comma-separated list of source frames whose WRAM is also written whole;
the terminal checkpoint is always captured even if the list omits it.
The source ROM must be the pinned J/U revision; the converter checks its hash.

`frame_capture.exe ROM MOVIE OUTPUT_DIRECTORY FRAMES` is built beside it from the same instrumented checkout and
writes the picture the console showed on each requested source frame as `frame-N.png` (256 by 224, as Snes9x drew it),
for comparing the game's drawing with the cartridge's. `FRAMES` lists source frames or ranges, a range optionally
stepped: `1200,1300-1400,2000-3000/50`. Source frames are the `MOVIE`'s own frame numbers. Beside each
picture it writes `frame-N.cgram`, the console's 256 colour words after that frame, little-endian, to read which colours
a picture showed, `frame-N.apu`, the four bytes the CPU last wrote to the sound processor's ports (music, then sound
libraries 1-3), to read which sounds a frame requested, and `frame-N.aram`, the sound processor's 64 KiB of RAM, to read
the instruments and samples loaded, and `frame-N.vram`, the 64 KiB of video memory, to read the characters a picture was
drawn from. An optional fifth argument `FIRST-LAST` writes `audio.wav`, the console's stereo
output while those source frames play.

Observed instruction boundaries, cross-checked against the pinned disassembly:

- `$80:9459`: accepted-NMI controller-read entry. Capture the completed preceding
  update before replacing its held/new input words.
- `$80:9496`: controller-read return. Record the actual held/new input consumed.
- `$82:8948`: main-loop entry before HDMA and RNG.
- `$82:897A`: completed outer update before its NMI wait.
- `$80:8338`: explicit NMI wait entry, useful for coroutine classification.
- `$85:8080`: `MessageBox_Routine` entry, the first frame of the box's own polling.
- `$85:80BA`: `MessageBox_Routine`'s common return. The dispatch may run on past it
  (a save station writes SRAM), so frames after it are the dispatch's, not the box's.

`input-events.csv` preserves their order and source movie frame. Each compressed
checkpoint record contains little-endian source-frame and boundary-PC words
(two 32-bit integers), followed by 128 KiB WRAM. The final record has PC zero and
contains the original movie's terminal state. The converter verifies these records
against the event stream, preserves all input edges and refuses ambiguous traces.

The movie counter becomes unavailable when Snes9x finishes playback. The adapter
records the terminal iteration with the original declared movie length, while
allowing that already-running emulator iteration to finish. No extra `retro_run`
is executed afterward.

A movie run (`godot/movie.ps1`) compares selected gameplay fields and stops at the
first mismatch. A successfully converted movie is not proof that the game matches
it. Full capture artifacts remain private, and the converter's manifest records hashes
rather than embedding WRAM or ROM data. The committed compact trace keeps the
initial record's WRAM and, for every later record, only the WRAM ranges its layout
names (`tools/replay-trace-compactor/layouts.json`).

Manifest v3 records the APU-upload flag (`$0617`), door-scroll counter (`$0925`),
completed-scroll flag (`$0931`), game state and door dispatcher at each boundary.
It folds only proven, neutral-input, post-scroll APU waits into their enclosing
outer dispatch. Every removed input remains in `excludedUploadInputs`; retained
updates map to the original private checkpoint records. Non-neutral inputs,
concurrent moving owners or an unfinished terminal upload refuse normalization.
The original input/WRAM stream is still validated in full before conversion.

See `docs/smv-gameplay-parity.md` for the conversion rules. Run `python tests/smv-timing.Tests.py`
for classification, completed-boundary mapping, and unsafe-collapse rejection.

Manifest v4 also supports power-on movies: it folds the native boot prelude
before the first main-loop dispatch (`initialRecord`) and retains the last
controller read of each door music wait as `hardwareWaitLatch`, so held buttons
no longer require neutral input. The capture adapter itself is unchanged; Snes9x's
own `S9xMovieOpen` performs the reset and SRAM restore.

Manifest v7 models `CommonBootSection` ($80:8482), which clears bank $7E before
`MainGameLoop` at power-on and again when quitting from game over or soft resetting.
A main-loop dispatch entered with game state and NMI counter both zero consumes the
cleared controller latch, so its update's input is zero and the next read's edge starts
from zero. When the clear follows another dispatch under the same controller read (the
game-over menu jumps into the boot without waiting for NMI), the post-boot dispatch
becomes its own update with no checkpoint of its own: its predecessor's
`expectedRecord` is null. A power-on movie's first dispatch must show the clear.

Manifest v8 is what the converter writes now: it adds `startFrame`, the movie's frame a trace begins at where that is not
the movie's start, and `consoleResets`, the reads of each reset made in the movie. The committed traces are v7 and v8.

Snes9x opens a movie's start state with `gzdopen`, so an uncompressed reset-start SRAM
or snapshot is read as-is.
