# SYNC
A single-lane timing guide for Geometry Dash with falling-circle cues, practice-mode recording, customizable visuals, and a live click countdown.

SYNC works like a one-lane osu!mania. Circles fall down a lane and land inside the ring at the bottom exactly when you need to click. Every click is judged PERFECT / GREAT / GOOD / MEH / MISS, with early/late in milliseconds, combo and accuracy. **It never clicks for you.** It only shows timing and grades your own clicks.

The SYNC window is **hidden from screen capture**, so OBS, Discord screen share, TikTok LIVE Studio, Game Bar, Snipping Tool and similar tools don't record it.

## How it fits together

```
Geometry Dash + SYNC Bridge (Geode mod)  --Local\CircleGuide-v1-->  SYNC.exe (capture-hidden overlay)
   simulation frame, level, practice/          memory-mapped          falling circles, judgements,
   pause/death, your own jump inputs           event ring             recorder, replay files
```

- **SYNC Bridge** (`bridge/`) is a small read-only Geode mod for GD 2.2091 / Geode 6.1.0. It never presses buttons or changes gameplay. It publishes:
  - the simulation frame `PlayLayer::m_gameState.m_currentProgress`, made absolute on start positions. The counter runs at 480 per second: GD adds 2 per 240 Hz physics step
  - level ID and name
  - practice, paused, dead, platformer and active flags
  - player one's jump presses and releases
  - resets and checkpoint respawns, practice changes, completion and quitting
- **SYNC.exe** (`src/`) is the overlay. It runs as a separate window, because anything drawn inside GD's own window would show up in recordings.

Timing works the way zBot's does: every click is keyed to the simulation frame, not to wall-clock time. Cues therefore line up exactly across attempts, checkpoints and FPS settings.

### Protocol

The bridge creates a named memory-mapped file, `Local\CircleGuide-v1`, using `CreateFileMappingW`. The exe opens it read-only.

- **Header** (64 bytes): magic `0x31474343`, version 1, game PID, bridge build, and the latest published sequence number.
- **Event ring**: 4096 slots of 128 bytes each. Each event holds its sequence number, type, frame, level ID, flags, button, down state, TPS and level name.

One writer on the game's main thread publishes each event in this order:

1. Set the slot's sequence number to 0.
2. Write the payload.
3. Issue a release fence.
4. Write the slot's sequence number.
5. Write the header's sequence number.

The reader checks the slot's sequence number before and after copying each event, so it never accepts a torn or overwritten event. If it falls more than 4096 events behind, it stops recording with an error and saves what it has. State telemetry is sent at about 60 Hz from a scheduled callback; inputs and lifecycle events are always sent. A second running GD instance is refused rather than allowed to share the mapping.

## Recording replays

1. Press **Record** (⚙ or **Ctrl+Shift+R**) to arm the recorder. It refuses to arm without a working bridge connection.
2. Start or restart the level in **practice mode**. The take begins at frame 0 or 1.
3. Play it. When you respawn at a checkpoint on frame F, SYNC keeps the inputs before F and drops the rest, using a binary search to find the cut point. If you were still holding jump, it adds a release at F. Restarting from frame 0 clears the take. Dying doesn't stop recording.
4. The take is saved when you press Stop, finish the level, quit it, leave practice mode, close SYNC, or exit the game. Pausing or alt-tabbing never stops it.

Replays are saved as versioned JSON in `%APPDATA%\SYNC\replays\<level>_<id>_<timestamp>.cguide.json`. Each file holds `Version`, `LevelId`, `LevelName`, `Tps` and `Inputs` (`Frame`, `Down`). SYNC writes to a temp file first, then moves it into place.

- Empty takes count as failed captures and aren't saved.
- If saving fails, the take stays in memory until you use **Retry save**.
- On loading, SYNC rejects files with the wrong version or TPS, an oversized file, negative or out-of-order frames, or bad entries.

Files saved before v3.1 are labelled 240 TPS but hold the same 480-per-second counter; SYNC recognises and reads them correctly.

Cues appear only for the newest replay whose level ID **and** name match the level you're playing. Start positions are the one exception, described below. You can also drag a `.gdr` macro (zBot 3, xdBot and other GDR v1 bots) onto the lane to import it as a replay.

## Start positions

SYNC detects start positions by itself. When an attempt begins at one, the lane jumps to the first click after it, and earlier clicks don't count as misses. Switching start positions, or turning them off, moves the lane on the next attempt.

- **How it finds the spot:** the bridge reports your position in the level. Each recording stores where the run was at every moment (a `.track` file next to it), so SYNC looks up when the recorded run was at your start position. GD's own start position time is only used as a first guess: it is meant for syncing music and can be about 70 ms off.
- **Recordings without positions** (made before v3.2, or imported macros) use the approximate time until you play the level once from its real start with that recording loaded. Practice mode works.
- **Start-pos copies:** a copy such as *NutZ StartPos* is a separate level with its own ID. If it has no replay that reaches the start position, SYNC uses one from the original (*NutZ*). It matches names after dropping endings like `startpos`, `sp` and `copy`, including ones cut off by GD's 20-character limit.
- **Recording from a start position** replaces only the part you played and keeps the rest of the replay.
- Platformer levels aren't supported, because they have no fixed timeline.

## Delay

The lane is drawn for the moment you will see it. The bridge timestamps every event, so SYNC knows how old each one is, and SYNC draws about 1.5 screen refreshes ahead (9 ms at 164 Hz), measured from your own screen. What remains, such as your mouse, keyboard and reaction, is what *Set offset from my clicks* is for.

## Install

SYNC is a single file, `SYNC.exe`, and needs Windows 10 2004+ or Windows 11. Install [Geode](https://geode-sdk.org) first, then:

1. Run `SYNC.exe`. Each time it starts, it finds Geometry Dash through Steam and detects your GD version. It reads `GeometryDash.exe`'s build timestamp using the same table Geode uses, and falls back to Geode's log. It carries a **SYNC Bridge** build for each supported version (**GD 2.2081** with Geode 5.11.2, and **GD 2.2091** with Geode 6.1.0) and picks the matching one:
   - If the mod is missing or out of date, SYNC installs it into `geode\mods`, then opens the lane. If Windows denies access, it offers to retry with administrator rights.
   - If the mod is already current, SYNC just opens the lane.
2. Start Geometry Dash **windowed or borderless**, or restart it if it was already open, and open a level.

Pass `--no-install` to skip the check.

## Controls

- **⚙** (top right): settings. Record/Stop, Retry save, capture protection, always on top, practice-only mode, scroll speed, visual offset, opacity, demo, and the replays folder.
- **Ctrl+Shift+R**: arm or stop recording.
- **Scroll time, Visual offset, Opacity** (⚙): drag the slider or type a number. Negative visual offsets show cues earlier.
- **Set offset from my clicks** (⚙): SYNC measures how early or late you click on notes that stand alone, on any level. After 10 of them, this button sets the visual offset to match, for every level.
- **Shape** (⚙): switches the notes and receptor between **Circle**, **Arrow** (up arrows falling into an arrow outline) and **Line** (flat bars falling onto a hit line across the lane, like osu!mania). It's saved between launches. `--shape=circle|arrow|line` overrides it at launch.
- SYNC doesn't appear on the taskbar or in Alt+Tab. Use **Ctrl+Shift+H** to bring it back, or **✕** to quit.
- With *Always on top* on, SYNC re-asserts itself above other windows four times a second, so a game going fullscreen doesn't bury it. It doesn't steal focus while doing this. This works with Geometry Dash's borderless or windowed fullscreen. True exclusive fullscreen can't be covered by any normal window.
- Drag the lane to move it. Drag the bottom-right corner to resize.
- **Ctrl+Shift+H**: show or hide the window.
- **Ctrl+Shift+P**: turn capture protection on or off.
- **Demo**: try the lane without the game, using Space / Z / X.
- Command line: `--demo` starts the demo, and `--visible` starts with capture protection off (for screenshots and tutorials).

## Build

```
build.cmd
```

This builds `build\SYNC.exe` with the C# compiler that ships with .NET Framework 4.x. The bridge mod is built by GitHub Actions (`.github/workflows/bridge.yml`) using the Geode SDK. The C++ struct sizes and offsets are checked at compile time.

To embed the bridge mod, download it first. `build.cmd` picks it up from `build\bridge\`:

```
gh run download -R crankity/SYNC -n sync-bridge -D build\bridge
```

```
tests\run-tests.cmd
```

This runs the test suite. A fake bridge writes the exact protocol, and the tests drive the real reader, recorder, session and replay store. They cover:

- the full chain: press → event → recorder → checkpoint trim → Stop → file → reload → cue position
- death, pause, game exit and restart, a missing bridge, and a version mismatch
- buffer overflow, torn slots and duplicate inputs
- empty takes, save failure and retry, and file validation

## Ratings

PERFECT is within 8 ms of the recorded click, GREAT 22 ms, GOOD 45 ms and MEH 120 ms. The exact error is shown under every rating. Hard jumps can need even more precision than PERFECT, and a recorded click may sit near the edge of what survives.

## Fair play

SYNC is a practice tool. Leaderboards such as Pointercrate don't allow live input aids ("Live Markers") on submitted records, and hiding a tool you used counts against you. Turn SYNC off, or use *Only show in practice mode*, for any run you plan to submit.

## Limits

- Capture hiding can't beat a phone camera pointed at the screen or an HDMI capture card.
- The overlay can't sit over GD in exclusive fullscreen.
- Only player 1's jump button is used (one lane).
