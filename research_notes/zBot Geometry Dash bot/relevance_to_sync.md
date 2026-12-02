# What SYNC (GD timing guide) can learn from zBot and similar GD bots

Research date: 2026-12-01. Primary sources: zBot source (FigmentBoy/zBot, `main`, last push 2026-08-09), GDReplayFormat (maxnut/GDReplayFormat at the commit zBot pins), Click Between Frames source (theyareonit/Click-Between-Frames), Geode bindings (geode-sdk/bindings, newest folder `bindings/2.2091`), Pointercrate guidelines and its Allowed Mods spreadsheet (last updated 2026/11/19), Microsoft Learn. No binaries were downloaded or run.

## How do zBot and other bots get game state (tick, level time/X, death/respawn, checkpoints, attempt resets), and how would an external overlay or a Geode mod get the same data?

### Takeaway
zBot is a Geode mod. It gets all its state by hooking a small set of game functions: `GJBaseGameLayer::handleButton` (inputs), `PlayLayer::resetLevel` (respawns and checkpoint loads), `PlayLayer::init/levelComplete/onExit`, `createCheckpoint/removeCheckpoint/togglePracticeMode`, and `GJBaseGameLayer::processCommands/update/getModifiedDelta` (ticks). Its timeline key is the integer tick counter `m_gameState.m_currentProgress`. An external program can only get this by reading process memory at offsets that change with every GD version. A small Geode "bridge" mod is far more robust.

### Cited Findings
- zBot's `mod.json` targets Geode 5.8.2 and GD 2.2081 (win/mac), with `"early-load": true`. Version is v3.0.0-beta.12, id `fig.zbot`. — [zBot mod.json](https://github.com/FigmentBoy/zBot/blob/main/mod.json)
- Recording hook: `$modify(GJBaseGameLayer) void handleButton(bool down, int button, bool p1)` calls the original, then if recording runs `addInput(m_gameState.m_currentProgress - 1, button, p2, down)`. P2 counts only when `!p1 && m_levelSettings->m_twoPlayerMode && m_gameState.m_isDualMode`. — [zBot src/recordmanager.cpp](https://github.com/FigmentBoy/zBot/blob/main/src/recordmanager.cpp)
- Attempt and respawn handling: the `PlayLayer::resetLevel()` hook runs after the original. It calls `purgeAfter(m_gameState.m_currentProgress)`, which deletes all inputs at or after the respawn tick. It then inserts a synthetic release input at that tick (and one for P2 in dual 2-player mode). After a checkpoint respawn, `m_currentProgress` is the checkpoint's tick. After a full restart it is the start. — [zBot src/recordmanager.cpp](https://github.com/FigmentBoy/zBot/blob/main/src/recordmanager.cpp)
- Lifecycle: `PlayLayer::init(GJGameLevel*, bool useReplay, bool dontCreateObjects)` creates a new replay that stores level ID and name. `levelComplete()` and `onExit()` save the replay. — [zBot src/recordmanager.cpp](https://github.com/FigmentBoy/zBot/blob/main/src/recordmanager.cpp)
- Playback: zBot hooks `GJBaseGameLayer::processCommands(float delta, bool isHalfTick, bool isLastTick)`. Each tick it sends every stored input with `frame < m_gameState.m_currentProgress` to `GJBaseGameLayer::handleButton`. A separate "clickbot" cursor plays click sounds early, using `offset = framerate * 0.1` (about 0.1 s of lookahead). This lookahead pattern maps directly onto a "show the cue N ms ahead" design. — [zBot src/playbackmanager.cpp](https://github.com/FigmentBoy/zBot/blob/main/src/playbackmanager.cpp)
- On `resetLevel`, playback moves its input index forward past every input with `frame < m_currentProgress`. This is how it re-syncs after a checkpoint respawn. — [zBot src/playbackmanager.cpp](https://github.com/FigmentBoy/zBot/blob/main/src/playbackmanager.cpp)
- Practice checkpoints: zBot hooks `PlayLayer::createCheckpoint()` (push saved player state), `removeCheckpoint(bool)` (pop), `togglePracticeMode(bool)` and `init` (clear), and `resetLevel()`, where it restores the last checkpoint's extra state (for example `PlayerObject::m_yVelocity`). — [zBot src/practicemode.cpp](https://github.com/FigmentBoy/zBot/blob/main/src/practicemode.cpp)
- TPS control: zBot hooks `GJBaseGameLayer::update(float dt)` to run fixed `1/tps` steps (default `tps = 240`). It hooks `getModifiedDelta` to return `1/tps` and scales `CCScheduler::update` for speedhack. It also has frame advance. — [zBot src/physicsbypass.cpp](https://github.com/FigmentBoy/zBot/blob/main/src/physicsbypass.cpp), [zBot src/zBot.hpp](https://github.com/FigmentBoy/zBot/blob/main/src/zBot.hpp)
- Current Geode bindings (folder `2.2091`) define `class GJGameState` with `double m_totalTime; double m_levelTime; unsigned int m_currentProgress; CCPoint m_cameraPosition;` and more. They declare `PlayLayer::resetLevel`, `createCheckpoint`, `removeCheckpoint(bool first)`, `loadFromCheckpoint(CheckpointObject*)`, `storeCheckpoint`, `togglePracticeMode(bool)`, `levelComplete`, `startGame`, `delayedResetLevel`, `destroyPlayer(PlayerObject*, GameObject*)`, `updateProgressbar`, the field `m_isPracticeMode`, and `GJBaseGameLayer::handleButton(bool down, int button, bool isPlayer1)`. Each comes with per-platform addresses (for example Windows `resetLevel = win 0x518c00`). — [geode-sdk/bindings 2.2091 GeometryDash.bro](https://github.com/geode-sdk/bindings/tree/main/bindings)
- The newest bindings folder is 2.2091, but zBot's mod.json still targets 2.2081. This shows how version-pinned these hooks and addresses are. Other forks exist that only re-target CBF to 2.2091 (for example `zermint/ClickBetweenFramesFor2.2091`). — [geode-sdk/bindings](https://github.com/geode-sdk/bindings), [zBot mod.json](https://github.com/FigmentBoy/zBot/blob/main/mod.json)
- Click Between Frames uses the same hook surface. It hooks `GJBaseGameLayer::handleButton` with `Priority::VeryEarly`, plus `processCommands`, `getModifiedDelta`/`update`, `PlayLayer::resetLevel`/`levelComplete`, `PlayerObject::update`, `CCEGLView::pollEvents` (raw input timestamps) and `CCScheduler::update`. — [CBF src/main.cpp](https://github.com/theyareonit/Click-Between-Frames/blob/main/src/main.cpp)

### Inferences
- The minimum set of hooks SYNC would need in a Geode bridge:
  - `GJBaseGameLayer::handleButton` to record the player's own clicks with tick, button, P1/P2 and down/up.
  - `PlayLayer::resetLevel` for the attempt start or respawn tick. Read `m_gameState.m_currentProgress` after calling the original. Also read `m_isPracticeMode` and the checkpoint count.
  - `PlayLayer::destroyPlayer` for death, with the tick or percent at death.
  - `createCheckpoint`/`removeCheckpoint`/`togglePracticeMode`.
  - `levelComplete`, `init`/`onExit` for level ID and session boundaries.
  - A per-tick or per-frame hook (`processCommands` or `update`) to stream the current tick and `m_levelTime`.
- Recommended architecture: keep SYNC's separate always-on-top, capture-excluded window. Add an optional tiny Geode mod that publishes `{levelID, attempt, practice?, tick, levelTime, playerX, event}` over a named pipe or a shared-memory ring buffer. The overlay renders from that data. This keeps the capture-exclusion benefit and avoids fragile external memory scanning.
- A pure external overlay (no mod) would need `ReadProcessMemory` pointer chains to `PlayLayer` → `m_gameState.m_currentProgress`. The bindings file shows that addresses and layouts change per GD build (2.2081 → 2.2091), so every GD update would break it. Inference only: no external GD memory-reader source was reviewed.

### Gaps
- Could not inspect xdBot source. The xdBot repos found are binary-only ports, such as `CamelliaOffical/XDBot-2.7`, which contains just a `.geode` file plus README. Did not review Echo or ReplayBot. Both are pre-2.2 era tools; no current public source was found during this session.
- Did not verify the exact semantics of `m_currentProgress` for every edge case (pause, the start-delay countdown, timewarp/speed portals). Treat it as "physics ticks since level start" as zBot does.
- The zBot submodules (zPracticeMode, zClickbot, zKeyChecker) are separate repos and were not examined. zKeyChecker is the paid-key check.

## How are clicks recorded (frame vs time vs X position), and which reference is most robust across attempts and checkpoints? What do 240 TPS, FPS/TPS settings and CBF change?

### Takeaway
Modern GD 2.2 bots record clicks as an integer physics-tick index (`m_currentProgress`) plus a stored `framerate`/TPS, usually 240. Tick index is the most robust reference for SYNC: it is deterministic across attempts, checkpoint respawns land on an exact tick, and it is unaffected by render FPS. Time (`tick / tps`) is only a conversion for display. X position is not monotonic in time once speed portals, teleports and timewarp come in, so it is a poor primary key, though still useful for drawing.

### Cited Findings
- The gdr `Input` struct is `uint32_t frame; int button; bool player2; bool down;`. `Replay` stores `float framerate = 240.f` and has `frameForTime(double time) = time * framerate`. — [GDReplayFormat gdr.hpp](https://github.com/maxnut/GDReplayFormat/blob/9c32b5529067901418ea6e4dfbd36437dc8712bc/include/gdr/gdr.hpp)
- zBot sets `currentReplay->framerate = tps` (default 240). It computes `duration = inputs.back().frame / framerate`. — [zBot src/zBot.hpp](https://github.com/FigmentBoy/zBot/blob/main/src/zBot.hpp), [zBot src/replay.hpp](https://github.com/FigmentBoy/zBot/blob/main/src/replay.hpp)
- zBot records `m_currentProgress - 1` inside `handleButton`. That is an off-by-one convention: the input belongs to the tick just processed. Playback fires inputs whose `frame < m_currentProgress`. — [zBot recordmanager.cpp](https://github.com/FigmentBoy/zBot/blob/main/src/recordmanager.cpp), [playbackmanager.cpp](https://github.com/FigmentBoy/zBot/blob/main/src/playbackmanager.cpp)
- CBF README: inputs register "in between visual frames", which greatly improves precision at low FPS. Vanilla "Click Between Steps" is limited to 480 TPS precision, while CBF has effectively no hard limit. CBF overrides the vanilla "Click On Steps"/"Click Between Steps" options. 2.2 stutters at FPS values that are not factors or multiples of 240 unless Physics Bypass is used; recommended FPS values are 60, 80, 120 or 240. — [CBF README](https://github.com/theyareonit/Click-Between-Frames/blob/main/README.md)
- CBF README, known issues: "This mod does not work with bots". zBot soft-toggles CBF off whenever zBot is recording or playing (`cbf->setSettingValue<bool>("soft-toggle", state != NONE)`). — [CBF README](https://github.com/theyareonit/Click-Between-Frames/blob/main/README.md), [zBot clickbetweenframescompat.cpp](https://github.com/FigmentBoy/zBot/blob/main/src/clickbetweenframescompat.cpp)
- CBF timestamps each OS input and computes a sub-step fraction `inputTime = fmod(timestamp - lastFrameTime, stepDelta) / stepDelta`. It then splits the physics step at that fraction. — [CBF src/main.cpp](https://github.com/theyareonit/Click-Between-Frames/blob/main/src/main.cpp)

### Inferences
- SYNC's canonical cue key should be `(levelID, tick @ tps)`. Store a float `subTick` field as well, so CBF users keep sub-tick precision. Display "time until click" as `(cueTick - currentTick)/tps` seconds, and scroll the note highway by tick delta, not wall-clock time. Ticks advance at the physics rate, so cue spacing stays constant regardless of render FPS.
- When the overlay gets live state from a mod, re-anchor on every `resetLevel` to `m_currentProgress`. A checkpoint respawn then moves the highway to the right spot, the same way zBot's playback index skips ahead. Between messages, extrapolate with a local high-resolution clock at `tps` ticks/s to hide IPC latency.
- Merging practice recordings: copy zBot's `purgeAfter(respawnTick)` logic. When the player respawns at a checkpoint, discard recorded clicks at or after that tick, then append new ones. The result is a single clean "best path" through the level built from practice attempts.
- X position is still useful for features keyed to the visuals (for example drawing cues at object positions). It needs a tick→X table sampled per attempt; do not use it as the timeline.
- If a user runs at non-240 TPS (zBot or physics-bypass settings), tick indices are relative to that TPS. Always store `tps` with a timeline and convert on import.

### Gaps
- Did not confirm from a primary source whether vanilla 2.2's internal step rate is fixed at 240 for all settings. zBot's default and the CBF README's 240-multiple advice strongly suggest it, but no RobTop documentation was found.
- No source confirmed how `m_currentProgress` behaves when a level uses timewarp triggers. Since it counts steps, timewarp probably changes ticks per second of song time, but this is unverified.

## How could SYNC import zBot and other macro files to build cue timelines?

### Takeaway
zBot v3 saves `.gdr` files in the shared GDReplayFormat ("GDR"). That is MessagePack-encoded JSON (or plain JSON as `.gdr.json`) with a simple schema, which makes import easy. Convert press events (`down: true`, ignoring the synthetic release zBot inserts on resets) into cues at `frame / framerate` seconds. xdBot macro collections also circulate as `.gdr`/`.gdr.json`.

### Cited Findings
- zBot saves to `<Geode mod save dir>/replays/<name>.gdr` using `exportData(false)`, which produces MessagePack. Its loader accepts the filename with or without `.gdr`. `ZBF_VERSION 3.0f` is defined. Author is filled from `GJAccountManager::m_username`. — [zBot src/replay.hpp](https://github.com/FigmentBoy/zBot/blob/main/src/replay.hpp)
- GDR top-level keys: `gameVersion` (float), `description`, `version` (float, default 1.0), `duration` (float seconds), `bot: {name, version}`, `level: {id (uint32), name}`, `author`, `seed`, `coins`, `ldm` (bool), `framerate` (float, optional on import, default 240), and `inputs: [...]`. Each input has `frame` (uint32), `btn` (int), `2p` (bool), `down` (bool), and can carry bot-specific extension keys. Import tries `json::from_msgpack` first and falls back to `json::parse`. — [GDReplayFormat gdr.hpp](https://github.com/maxnut/GDReplayFormat/blob/9c32b5529067901418ea6e4dfbd36437dc8712bc/include/gdr/gdr.hpp)
- `btn` is GD's `PlayerButton` enum. zBot uses `PlayerButton::Jump` for the reset-release. In 2.2, platformer Left and Right exist as other values. — [zBot recordmanager.cpp](https://github.com/FigmentBoy/zBot/blob/main/src/recordmanager.cpp)
- zBot's `mod.json` puts the replay folder under Geode's per-mod save directory (`Mod::get()->getSaveDir()`). — [zBot src/replay.hpp](https://github.com/FigmentBoy/zBot/blob/main/src/replay.hpp)
- A public macro repo describes its contents as "Only macros using, .gdr, .gdr.json" for xdBot. — [GitHub search result: iZySCRIPT-rebeellion/XDBot-Macros](https://github.com/iZySCRIPT-rebeellion/XDBot-Macros)

### Inferences
- Import algorithm for SYNC:
  1. Read the bytes and try MessagePack (any msgpack library), falling back to JSON.
  2. Read `framerate` (default 240) and `level.id`.
  3. Make a cue for every input with `down == true` (P1 lane, or a P2 lane if `2p`). Hold length = next matching `down == false` frame minus the press frame.
  4. Drop zero-length release-only artifacts, which come from zBot's reset inserts.
  5. Use `cueTime = frame / framerate`.
  6. Match `level.id` to the level being played so the right timeline loads automatically.
- Because replays are bot-perfect, offer an "humanize/early window" display option. Even so, the cue tick is exact.
- SYNC could write its own practice recordings as GDR too (bot name "SYNC"). That makes them interoperable and inspectable, but they would also be loadable by bots, which is a fair-play consideration (see below). A SYNC-specific extension or a separate format avoids SYNC recordings being trivially played back by bots.
- Older formats (pre-2.2 zBot `.zbf`, Echo/ReplayBot JSON) use FPS-based frames from 2.1. They would need conversion and are low priority.

### Gaps
- The GDReplayFormat README returned 404 at the pinned commit, so there is no official prose spec. The schema above comes from the header code.
- The xdBot extension fields and any newer GDR "version 2" changes (for example physics-extension data in `physics_extension.hpp`) were not inspected.

## External overlay vs in-game Geode mod: latency, sync accuracy, anti-cheat/leaderboard, install. Would an in-game overlay still be hidden from capture?

### Takeaway
An in-game (Geode) rendered overlay would not be hidden from capture. `SetWindowDisplayAffinity` works only on a whole top-level window, and drawing inside GD's window makes the cues part of GD's captured frames. The best design is a hybrid: a Geode mod for exact state and timing, plus SYNC's separate capture-excluded window for rendering, synced over IPC. Rendering in-game gives the best frame-accurate sync but shows up in recordings.

### Cited Findings
- `SetWindowDisplayAffinity` takes "a handle to the top-level window". It fails "on a non top-level window". `WDA_EXCLUDEFROMCAPTURE` (Windows 10 2004+) makes the window "not appear at all" anywhere except the monitor. Earlier versions behave like `WDA_MONITOR` (window shows as empty content). It works only while DWM composes the desktop. Microsoft says it is not DRM and gives no guarantee. — [Microsoft Learn: SetWindowDisplayAffinity](https://learn.microsoft.com/en-us/windows/win32/api/winuser/nf-winuser-setwindowdisplayaffinity)
- zBot draws its GUI in-game through `gd-imgui-cocos` (a CPM dependency), so its UI is part of GD's own render. — [zBot CMakeLists.txt](https://github.com/FigmentBoy/zBot/blob/main/CMakeLists.txt)
- Geode mods install from the in-game Geode index (CBF: "Install Geode, then install this mod from the Geode index"). — [CBF README](https://github.com/theyareonit/Click-Between-Frames/blob/main/README.md)
- Pointercrate's allowed-mods sheet lists only Geode mods, plus Mega Hack/QOLMod/Eclipse/Prism/GDH tabs. It says any unlisted mod "should still be used at your own risk and can potentially lead to a rejection of your record". — [Pointercrate Allowed Mods spreadsheet](https://docs.google.com/spreadsheets/d/1evE4nXATxRAQWu2Ajs54E6cVUqHBoSid8I7JauJnOzg/edit?usp=sharing)

### Inferences
- **Latency and sync:**
  - An in-game mod reads `m_currentProgress` on the same tick it renders, so sync is exact.
  - External window plus bridge mod: adds IPC delay (shared memory takes microseconds) plus a different compositor/present path. Expect at most about one display frame of offset. Correct for it with timestamped messages and client-side extrapolation, plus a user "visual offset" calibration slider, as in rhythm games.
  - External window with no mod: either memory polling (fragile per version) or pure audio/clock estimation (drifts, cannot see deaths or checkpoints). Not recommended.
- **Capture:** keeping rendering in SYNC's own top-level window is the only way to keep `WDA_EXCLUDEFROMCAPTURE`. An exclusive-fullscreen GD may hide or bypass a topmost overlay window. Recommend borderless/windowed GD. (Inference; not tested.)
- **Install:** a Geode mod is one click from the index if it gets accepted, though index review may decline a "timing guide". A side-loaded `.geode` is easy too. The external EXE then only needs to find the pipe.
- **Anti-cheat and leaderboards:** GD has no kernel anti-cheat. A read-only bridge mod that does not modify physics or inputs is technically low risk. List and leaderboard acceptance is a policy question (next section). Being hidden from capture does not make the tool acceptable. It removes the transparency reviewers rely on.

### Gaps
- Did not test whether OBS game capture of GD (hook-based) vs. window/display capture treats a topmost `WDA_EXCLUDEFROMCAPTURE` window differently. Microsoft's doc covers only "public operating system features and APIs".
- No measured IPC or overlay latency numbers were found.

## Fair play: is a visual timing guide a cheat under Pointercrate/Demonlist rules, and what disclosure is expected?

### Takeaway
Pointercrate has no entry for a "timing guide". Its closest rulings, though, say live input/position aids are not allowed during record attempts: "Live Markers" are not eligible, and Jump Markers or Death Markers may only be visible on death. Overlays must not hide gameplay, raw footage with real click audio is required, and hiding a tool's use is what leads to bans. SYNC should be framed and built as a practice tool: disable or clearly mark it during normal-mode runs, and never use capture-hiding to make a record look clean.

### Cited Findings
- Eligibility page: records cannot use hacks "designed to affect the gameplay in any way". Toggling an allowed hack to change difficulty "will be rejected!". "Live Markers" are not eligible, while on-death markers and other death-tracker features are fine. Pause buffering to time inputs is banned. About Smooth Fix: hiding its use is what leads to a ban. — [Pointercrate Guidelines: Eligibility](https://pointercrate.com/guidelines/eligibility/)
- Allowed Mods sheet (updated 2026/11/19): "Jump Markers — Jump markers should only be visible on death." "DeathMarkers — Death markers should only be visible on death." "Inputs Viewer — Not allowed if input interface obstructs gameplay or other important on-screen elements." Click Between Frames: allowed if not toggled mid-attempt; its "Physics Bypass" option is disallowed. zBot, xdBot and ToastyReplay-Lite are listed, but the color-coded allowed/not-allowed status did not survive the CSV export. "Practice Checkpoint Permanence — Run must start from the very beginning of the level." — [Pointercrate Allowed Mods spreadsheet](https://docs.google.com/spreadsheets/d/1evE4nXATxRAQWu2Ajs54E6cVUqHBoSid8I7JauJnOzg/edit?usp=sharing)
- Records page: posting a hacked record as legitimate leads to a ban. Publicly encouraging hacking methods is treated "as if they submitted a record that used them". Changing clicks that are naturally harder with CBF precision is not allowed. — [Pointercrate Guidelines: Records](https://pointercrate.com/guidelines/records)
- Guidelines index: "Raw footage is required for every submission!" Raw footage must include "an audio track with isolated click sounds", which must be "microphone audio and nothing else". Users of Mega Hack, Geode and other mods "are subject to additional requirements". Livestreams no longer count as raw footage (v3.0). — [Pointercrate Guidelines index](https://pointercrate.com/guidelines/index)
- Unlisted mods are used "at your own risk and can potentially lead to a rejection". Players can contact a List Editor on Discord about a specific mod. — [Pointercrate Allowed Mods spreadsheet](https://docs.google.com/spreadsheets/d/1evE4nXATxRAQWu2Ajs54E6cVUqHBoSid8I7JauJnOzg/edit?usp=sharing)

### Inferences
- A falling-note cue built from the player's own previous clicks or a bot macro does what "Live Markers" and live "Jump Markers" do: it tells the player in real time where and when to input. It should therefore be treated as not allowed for list records. Using it while hidden from capture on a submitted run would likely count as concealment, which risks a record rejection and a player ban.
- Recommended SYNC policies:
  - Default to active only in practice mode (the mod bridge can read `m_isPracticeMode`), or in normal mode only after an explicit user opt-in.
  - When active outside practice, show a visible in-game or in-capture watermark, or turn off capture exclusion.
  - Add a one-click "record-safe" mode that fully disables cues.
  - State in the README that SYNC is a practice/training aid, is not on Pointercrate's allowed list, and must be off for list submissions. Users can ask list editors via the Discord linked from the sheet.
  - Avoid writing practice recordings in a form bots can play directly, or at least label them, so SYNC is not seen as a macro pipeline.
- Capture exclusion is still legitimate for streaming or recording practice sessions without clutter. It should not be pitched as a way to hide the tool from reviewers.

### Gaps
- The sheet's colour-coded status (Allowed / Sometimes / Not Allowed) for zBot, xdBot, Jump Markers and others could not be extracted. The CSV export drops colours, and the HTML view loads lazily. A list editor should confirm.
- Did not review AREDL or other lists' (Platformer list, Challenge list) rules for timing aids. The search results show AREDL never allowed Physics Bypass. — [Pointercrate Guidelines index, via search summary](https://pointercrate.com/guidelines/)
- Did not check GD in-game leaderboard or RobTop policy on overlays. No primary source was found.
