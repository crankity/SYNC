# zBot shows how to build SYNC's timeline

zBot (FigmentBoy/zBot) is a **source-available, freemium Geode mod for Geometry Dash**. It records and plays back input macros at a fixed physics tick rate, 240 TPS by default. It keys every click to GD 2.2's integer tick counter `m_gameState.m_currentProgress` and saves macros in the shared **GDR (`.gdr`, MessagePack/JSON)** format ([repo](https://github.com/FigmentBoy/zBot)). The current build is **v3.0.0-beta.12 (2026-08-09)** for **GD 2.2081 on Windows and macOS**. It has about **181K Geode downloads** and 42 GitHub stars, and one developer has written all 77 commits. It still has no build for the current GD 2.2091, while Eclipse, GDH, Silicate and Mega Hack v9 already support it ([Geode index](https://geode-sdk.org/mods/fig.zbot), [Absolute store](https://absolllute.com/store/mega-hack)). The license is an Aseprite-style EULA that forbids redistribution. The paid "Pro" key ($4) removes a "Powered by zBot" watermark and unlocks replay import and the clickbot. The key-checking code lives in private submodules ([LICENSE](https://github.com/FigmentBoy/zBot/blob/main/LICENSE), [zbot.figmentcoding.me](https://zbot.figmentcoding.me/)). SYNC should not adopt zBot's code; the license alone rules that out. It should adopt zBot's design ideas: use the physics tick as the canonical timeline, re-anchor on respawn, trim practice recordings at the respawn tick, run a fixed lookahead offset for cues, and treat GDR as an import format. zBot also shows that anything drawn inside GD's own window cannot be hidden from capture. SYNC's capture-excluded overlay therefore needs to stay a separate window. If it wants exact timing, it should take its data from a small Geode "bridge" mod.

## A 240 TPS replay bot with a paywall

zBot's public feature set is narrow:

- **macro recording and playback**, with a Disable/Record/Playback switch
- a **TPS setting** (default 240) and a TPS bypass
- a **speedhack** that also pitches the game audio
- **frame advance**
- an in-game **ImGui GUI**

The default hotkeys are **B** (GUI), **V** (toggle frame advance) and **C** (step one frame), all rebindable in Geode settings ([mod.json](https://github.com/FigmentBoy/zBot/blob/main/mod.json), [gui.cpp](https://github.com/FigmentBoy/zBot/blob/main/src/gui.cpp)). The README advertises "practice fixes", real-time playback "at any framerate", and cross-platform macro sharing (Windows, Mac, and iOS through iCreate) ([README](https://github.com/FigmentBoy/zBot/blob/main/README.md)).

The "free" label needs a caveat. The code gates **replay import** (loading a saved file) and the **clickbot** behind a valid product key. A free user can therefore play back only the replay recorded in the current session, and the watermark is drawn whenever the bot is active ([gui.cpp](https://github.com/FigmentBoy/zBot/blob/main/src/gui.cpp), [about.md](https://github.com/FigmentBoy/zBot/blob/main/about.md)). The public source has no noclip, no video renderer, no FPS unlocker and no hitbox view. An "Internal Renderer" flag exists, but its checkbox is commented out and nothing reads it.

You install zBot through Geode (mod id `fig.zbot`). Replays are saved to `<mod save dir>/replays/<name>.gdr`. A replay auto-saves on level completion or exit, and you can also save it manually ([replay.hpp](https://github.com/FigmentBoy/zBot/blob/main/src/replay.hpp)). Several GitHub issues ask how to open or download the mod, which suggests onboarding is thin and real support happens on fig's Discord ([Issues](https://github.com/FigmentBoy/zBot/issues?q=)).

## Six Geode hooks and a tick counter do the work

zBot is a **C++23 CMake project** built on the Geode SDK. Its dependencies come via CPM: maxnut's **GDReplayFormat (libGDR)** for files, matcool's **gd-imgui-cocos** for the UI, and lodepng. It also uses three **private submodules**: zKeyChecker, zClickbot and zPracticeMode ([CMakeLists.txt](https://github.com/FigmentBoy/zBot/blob/main/CMakeLists.txt), [.gitmodules](https://github.com/FigmentBoy/zBot/blob/main/.gitmodules)). Every hook goes through Geode's `$modify`, not raw MinHook. Each part of the bot rests on one or two of those hooks:

**Recording.** zBot hooks `GJBaseGameLayer::handleButton(down, button, p1)`. It calls the original, then stores `{frame = m_currentProgress - 1, btn, 2p, down}`. Player 2 is recorded only in two-player dual mode ([recordmanager.cpp](https://github.com/FigmentBoy/zBot/blob/main/src/recordmanager.cpp)).

**Playback.** zBot hooks `processCommands(float, isHalfTick, isLastTick)`. On each tick it sends every stored input with `frame < m_currentProgress` back into `handleButton`. The clickbot uses a second cursor that runs **about 100 ms ahead** (`framerate * 0.1` frames) to play click sounds early ([playbackmanager.cpp](https://github.com/FigmentBoy/zBot/blob/main/src/playbackmanager.cpp)). Commit 216de4d ("Enforce compatibility with GDR", Nov 2024) introduced the off-by-one convention: record at `progress-1`, fire when `frame < progress`. Its purpose was to match other GDR bots ([commit 216de4d](https://github.com/FigmentBoy/zBot/commit/216de4d1f0d2f1df8efc76d9750bacf3bd1385bb)).

**Physics and TPS.** The hooked `GJBaseGameLayer::update(dt)` adds `dt` to a running total and runs `floor(total / (1/tps))` fixed steps of `1/tps`, carrying the remainder to the next frame. It suppresses rendering on every step except the last, and `getModifiedDelta` always returns `1/tps`. The physics delta is therefore fixed no matter what the render FPS is, which is why playback works "at any framerate". On playback reset, `tps` is set to the replay's stored framerate ([physicsbypass.cpp](https://github.com/FigmentBoy/zBot/blob/main/src/physicsbypass.cpp)). The speedhack scales `CCScheduler::update`'s `dt`, and speedhack audio sets the FMOD master pitch ([speedhackaudio.cpp](https://github.com/FigmentBoy/zBot/blob/main/src/speedhackaudio.cpp)).

**Practice handling.** On `PlayLayer::resetLevel`, the recorder deletes every input at or after the respawn tick. It then inserts a synthetic Jump release, so a held input does not stay stuck, and clears dash state ([recordmanager.cpp](https://github.com/FigmentBoy/zBot/blob/main/src/recordmanager.cpp)). The richer practice-fix module and the Click Between Frames (CBF) compatibility shim are both **commented out of the build** at HEAD. The 2.2081 build may therefore rely on GD 2.2's own checkpoint state, plus the input purge described above ([CMakeLists.txt](https://github.com/FigmentBoy/zBot/blob/main/CMakeLists.txt)). CBF's own README states it "does not work with bots", and zBot betas 4 to 6 declared it a breaking incompatibility ([CBF](https://github.com/theyareonit/Click-Between-Frames), [Geode versions](https://api.geode-sdk.org/v1/mods/fig.zbot/versions)).

**File format.** Since November 2024 zBot writes **GDR**. A GDR file is a MessagePack document (with a plain-JSON fallback) containing:

- metadata: `framerate` (default 240), `level{id,name}`, `bot{name,version}`, `author`, `duration`, `seed`, `ldm`
- an `inputs[]` array, where each input has `frame` (uint32), `btn` (GD `PlayerButton`), `2p` and `down`

([gdr.hpp @9c32b55](https://github.com/maxnut/GDReplayFormat/blob/9c32b5529067901418ea6e4dfbd36437dc8712bc/include/gdr/gdr.hpp)). The 2023 GD 2.1-era build used a different format, a binary `.zbf` file: a float delta, a version number, then per-player records of an int frame plus ASCII flags. The current code has no `.zbf` reader ([replay.hpp @2262d2a](https://github.com/FigmentBoy/zBot/blob/2262d2a/src/replay.hpp)). Some third-party sources still describe zBot as a `.zbf` bot. That is out of date; the source shows `.gdr`. ZCB3 can still convert legacy `.zbf` files ([ZCB3](https://github.com/zeozeozeo/zcb3)).

## Bursty maintenance has left zBot one GD version behind

The repo was created on **2023-03-09** under the earlier name zBot-Geode. Work came in three bursts:

| Period | What happened |
|---|---|
| Apr–Sep 2023 | GD 2.1 era, Geode v1 |
| Nov 2024 | Update to GD 2.206, then 2.2074; GDR switch; TPS bypass rewrite; clickbot moved to a submodule |
| Aug 2026 | One update: GD 2.2081, Geode 5.8.2, beta.12 |

([commits](https://github.com/FigmentBoy/zBot/commits/main)). The repo has **no GitHub releases or tags** and the version is still numbered beta. Android requests (#4, #9, #11, #14) have gone unanswered since 2024. When a user asked about GD 2.2091 in November 2026, Fig replied that he cannot support it "until Geode is updated" ([Issue #12](https://github.com/FigmentBoy/zBot/issues/12)). Third parties cannot reproduce the build, because the CI checks out the private submodules with a secret token ([build.yml](https://github.com/FigmentBoy/zBot/blob/main/.github/workflows/build.yml)). A maxnut PR adding practice fixes was closed unmerged with the comment that most of it was already "in the game or in zBot now" ([PR #1](https://github.com/FigmentBoy/zBot/pull/1)).

The license is not open source. It is an EULA adapted from Aseprite's: you may compile and modify the source "for your own personal purpose or to propose a contribution", but you may not distribute it, and reverse engineering is banned. GitHub classifies the license as "Other" ([LICENSE](https://github.com/FigmentBoy/zBot/blob/main/LICENSE)).

## Free open-source rivals outdownload and outfeature it

Download counts are the only hard reception data. zBot's **~181K** sits well below **xdBot (~1.75M)**, **GDH (~770K)** and the all-in-one **Eclipse Menu (~8.4M)**. It is ahead of the eight-month-old Silicate (~128K) ([xdBot](https://geode-sdk.org/mods/zilko.xdbot), [GDH](https://geode-sdk.org/mods/tobyadd.gdh), [Eclipse](https://geode-sdk.org/mods/eclipse.eclipse-menu), [Silicate](https://geode-sdk.org/mods/peony.silicate)). Its "over 10k users" claim is the developer's own. No Reddit threads, reviews or showcase videos specifically about zBot turned up. A community list flags its DRM and closed EULA, which is a sore point in a modding scene that leans toward open source ([CrimsonFork list](https://github.com/CrimsonFork/geometry-dash-macro-mods)).

| Tool | Cost / license | GD target (Dec 2026) | Notable features | Format |
|---|---|---|---|---|
| **zBot 3β** | Free + watermark; $4 Pro; EULA | 2.2081 (Win/Mac) | TPS bypass, speedhack, frame advance; Pro clickbot | GDR |
| **Mega Hack v9 Replay** | $5.99 one-time | 2.2091/2.2081/2.2074 (Win/Android) | Frame extrapolation past 240 TPS | GDR |
| **xdBot** | Free (Ko-fi) | 2.2074, ~2 yrs stale | Renderer, clickbot, noclip, trajectory, TPS bypass | .gdr/.gdr.json, imports .xd |
| **Eclipse Menu** | Free, EPL-2.0 | 2.2091 | GDR2 replay bot, editor playback, FFmpeg recorder | GDR2 |
| **GDH / Replay Engine** | Free, public source | 2.2091 (Geode 6) | Macro editor, backward frame stepping, recorder | REv3/REv4 |
| **Silicate** | Source on git.puppy.lgbt | 2.2091 | FFmpeg renderer, trajectory, multi-attempt replays | .slc3 |

Sources for the table: [Absolute store](https://absolllute.com/store/mega-hack), [xdBot](https://geode-sdk.org/mods/zilko.xdbot), [Eclipse](https://geode-sdk.org/mods/eclipse.eclipse-menu), [GDH](https://geode-sdk.org/mods/tobyadd.gdh), [Silicate](https://geode-sdk.org/mods/peony.silicate). The older GD 2.11 bots are historical: matcool's ReplayBot (the first with an internal renderer), Echo, TASBot, OmegaBot and yBot. Most never returned after 2.2's physics changes ([CrimsonFork list](https://github.com/CrimsonFork/geometry-dash-macro-mods)). For converting between formats, ZCB3 reads more than 40 macro formats ([ZCB3](https://github.com/zeozeozeo/zcb3)). zBot's remaining advantages are macOS support and its claim of vanilla playback physics. On features it now trails the free tools.

## What SYNC should take from zBot

**Use the tick as the timeline.** zBot and GDR record clicks as an integer physics tick plus a stored TPS. That reference is the same on every attempt, a checkpoint respawn lands on an exact tick, and render FPS does not affect it ([gdr.hpp](https://github.com/maxnut/GDReplayFormat/blob/9c32b5529067901418ea6e4dfbd36437dc8712bc/include/gdr/gdr.hpp)). SYNC's cue key should be `(levelID, tick, tps)`. Convert to time only for display, as `(cueTick − currentTick)/tps`, and scroll the falling circles by tick difference, not wall-clock time. X position goes backwards or jumps once speed portals and teleports appear. It is fine for drawing but should not be the timeline.

**Copy two pieces of zBot's logic.** For practice-mode recording, use zBot's purge-at-respawn rule: when the player respawns at a checkpoint, delete recorded clicks at or after that tick, then append new ones. The result is one clean path through the level, assembled from practice attempts ([recordmanager.cpp](https://github.com/FigmentBoy/zBot/blob/main/src/recordmanager.cpp)). For the click countdown, zBot's clickbot already shows the pattern: a second cursor that runs a fixed ~100 ms ahead of the playback cursor. Make the lead time a user setting, and re-anchor the cue index on every `resetLevel`, just as zBot's playback skips ahead to the respawn tick ([playbackmanager.cpp](https://github.com/FigmentBoy/zBot/blob/main/src/playbackmanager.cpp)).

**Import GDR macros.** Decode the file as MessagePack, falling back to JSON. Read `framerate` (default 240) and `level.id`. Turn each `down:true` input into a cue, with hold length taken from the next release. Drop the synthetic releases that zBot inserts on resets.

**Keep the overlay a separate window and get exact timing from a bridge mod.** Microsoft documents that `SetWindowDisplayAffinity` applies only to **top-level windows**. Anything drawn inside GD's window, the way zBot draws its ImGui panel, ends up in captured frames ([Microsoft Learn](https://learn.microsoft.com/en-us/windows/win32/api/winuser/nf-winuser-setwindowdisplayaffinity)). The best design is a hybrid. An optional tiny Geode mod would hook the same surface zBot and CBF use:

- `handleButton` for the player's clicks
- `resetLevel` for attempt starts and respawns
- `destroyPlayer` for deaths
- `createCheckpoint` / `removeCheckpoint` / `togglePracticeMode` for practice state
- `levelComplete`, `init` and `onExit` for level boundaries
- `processCommands` for the current tick

It would publish the tick, level time, `m_isPracticeMode` and these events over shared memory or a named pipe to SYNC's existing window. The overlay would extrapolate between messages and offer a visual-offset slider. All of these members and functions are declared in the current Geode bindings for 2.2091 ([geode-sdk/bindings](https://github.com/geode-sdk/bindings/tree/main/bindings)). The alternative, reading process memory from outside the game, would break with every GD build. zBot's lag across versions shows how often that happens. The bridge mod should not touch GD's physics or inputs, and should not depend on CBF, which is incompatible with bots and changes input timing.

**Treat SYNC as a practice tool for Demonlist purposes.** Pointercrate rules that **"Live Markers" are not eligible**, that jump and death markers may be visible **"only on death"**, and that concealing a tool's use is what leads to bans ([Eligibility](https://pointercrate.com/guidelines/eligibility/), [Allowed Mods sheet](https://docs.google.com/spreadsheets/d/1evE4nXATxRAQWu2Ajs54E6cVUqHBoSid8I7JauJnOzg/edit?usp=sharing)). It also requires raw footage with isolated microphone click audio ([Guidelines](https://pointercrate.com/guidelines/index)). A live falling-circle cue is effectively a live marker. That points to three policies:

- default to active only in practice mode, which the bridge mod can detect
- add a one-click "record-safe" mode that disables all cues
- describe capture exclusion as a way to keep streams uncluttered, never as a way to hide the tool from reviewers

## Conclusion

Most of zBot's value to SYNC is in its design, not its code. The license bars reuse, and the project has slipped behind the current game version. What it confirms is that a GD 2.2 timing tool should key everything to the physics tick and treat respawns as re-anchor-and-trim events. GDR is also a simple, widely shared format SYNC can read for free. The less obvious lesson is about where things are drawn. Exact timing needs code inside the game, but capture exclusion needs drawing outside it. That split, a read-only Geode bridge feeding a separate top-level window, is SYNC's main architectural choice. It also gives SYNC a fair-play position it can defend: the bridge can see when the player is in practice mode and turn the guide off in normal mode.

Two questions remain open:

- Pointercrate's color-coded allowed status for zBot and jump markers could not be extracted.
- How `m_currentProgress` behaves under timewarp triggers is unverified, so SYNC should test that before relying on tick-to-seconds conversion in such levels.
