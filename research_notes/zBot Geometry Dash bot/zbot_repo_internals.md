# zBot (FigmentBoy/zBot): repository internals, features, format, history

Research date: 2026-12-01. Primary method: shallow read of the public repo source (git clone, source only, nothing built or run), GitHub REST API (`gh api`), and the Geode mod index API (`api.geode-sdk.org/v1/mods/fig.zbot`). File and line references are to HEAD `17fd423` (2026-08-08) unless marked otherwise.

Key URLs:
- Repo: https://github.com/FigmentBoy/zBot
- Source files: https://github.com/FigmentBoy/zBot/tree/main/src
- mod.json: https://github.com/FigmentBoy/zBot/blob/main/mod.json
- CMakeLists.txt: https://github.com/FigmentBoy/zBot/blob/main/CMakeLists.txt
- Issues: https://github.com/FigmentBoy/zBot/issues?q=is%3Aissue
- Geode index API: https://api.geode-sdk.org/v1/mods/fig.zbot and https://api.geode-sdk.org/v1/mods/fig.zbot/versions
- GDR format lib (pinned commit): https://github.com/maxnut/GDReplayFormat/blob/9c32b5529067901418ea6e4dfbd36437dc8712bc/include/gdr/gdr.hpp
- Product site: https://zbot.figmentcoding.me/

## What does zBot do? (feature list)

### Takeaway
zBot is a Geode mod for Geometry Dash that records and plays back input macros at a fixed physics tick rate (TPS). The open-source part has record/playback, a TPS bypass, speedhack with audio pitch, frame advance, and an ImGui GUI. A clickbot, replay import and watermark removal are paid "Pro" features, and the key checker, clickbot and practice-fix code are in private submodules. The current source has no noclip, no video renderer and no built-in FPS unlocker.

### Cited Findings
- Repo description: "A free cross-platform Geometry Dash replay bot! With over 10k users, zBot is one of the most popular GD mods." — [GitHub API repo metadata](https://github.com/FigmentBoy/zBot)
- README capabilities: macro recording "including practice fixes, a built-in speedhack, and frame advance"; "Real-time macro playback at any framerate"; cross-platform macro sharing for Windows, Mac and iOS (via camila314's iCreate). — [README.md](https://github.com/FigmentBoy/zBot/blob/main/README.md)
- There are three states, `NONE`, `RECORD` and `PLAYBACK` (enum `zState`). The singleton `zBot` holds `speed` (default 1), `tps` (default 240), `frameAdvance`, `doAdvance`, `speedHackAudio` (default true), `clickbotEnabled`, and an unused `internalRenderer` flag. — [src/zBot.hpp](https://github.com/FigmentBoy/zBot/blob/main/src/zBot.hpp)
- GUI (ImGui), three panels:
  - Main panel: replay name and TPS, a Disable/Record/Playback radio switch, "Import Replay by name (must be in replays folder)", "Open Replays Folder", "Override Recording Name", and "Manually Save to File".
  - Utilities panel: current TPS, Speed and Frame, "Set TPS"/"Apply TPS" (applies only when the state is NONE or you are not in a level), and "Set Speed"/"Apply Speedhack".
  - Hacks panel: checkboxes for "Frame Advance", "Speedhack Audio" and "Clickbot". A commented-out "Internal Renderer" checkbox is also there.
  — [src/gui.cpp](https://github.com/FigmentBoy/zBot/blob/main/src/gui.cpp)
- Pro gating in code: the Clickbot checkbox resets itself and opens an "Upgrade to Pro!" popup when no valid key is present. Without a key, the Import Replay UI is replaced by "Upgrade to import replays!". — [src/gui.cpp](https://github.com/FigmentBoy/zBot/blob/main/src/gui.cpp)
- Watermark: if there is no key and the state is not NONE inside a PlayLayer, the renderer draws semi-transparent 100px text at the bottom center. The string is XOR-obfuscated in source (key1 `6g6tT67BOYXNQDd` XOR key2) and decodes to "Powered by zBot" (decoded by hand during this research). — [src/gui.cpp](https://github.com/FigmentBoy/zBot/blob/main/src/gui.cpp)
- about.md (shown in Geode) says: "The free version of zBot fully encompasses all of zBot's recording and playback features, with the inclusion of a watermark while the bot is in use". A product key bought online removes the watermark. — [about.md](https://github.com/FigmentBoy/zBot/blob/main/about.md)
- The product site lists "Free — Free Trial Version" and "Pro — $4.00" (Stripe checkout), plus a Discord support link and a manual. — [zbot.figmentcoding.me](https://zbot.figmentcoding.me/)
- Speedhack: hooks `CCScheduler::update(dt)` and calls the original with `dt * speed`. Speedhack audio: hooks `FMODAudioEngine::update` and sets the FMOD master channel group pitch to `speed` when the speed changes. — [src/physicsbypass.cpp](https://github.com/FigmentBoy/zBot/blob/main/src/physicsbypass.cpp), [src/speedhackaudio.cpp](https://github.com/FigmentBoy/zBot/blob/main/src/speedhackaudio.cpp)
- Frame advance: with `frameAdvance` set, `GJBaseGameLayer::update` returns without stepping. It steps exactly one tick of `1/tps` only when `doAdvance` is set by the "advance_frame" keybind. — [src/physicsbypass.cpp](https://github.com/FigmentBoy/zBot/blob/main/src/physicsbypass.cpp), [src/keybinds.cpp](https://github.com/FigmentBoy/zBot/blob/main/src/keybinds.cpp)
- Clickbot: during playback, a second index looks ahead `framerate * 0.1` frames (about 100 ms early) and calls `mgr->playSound(player2, button, down)`. `playSound` is implemented in the private `src/zClickbot` submodule. The resources include `clicks.zip`, `releases.zip`, `softClicks.zip` and `softReleases.zip`. — [src/playbackmanager.cpp](https://github.com/FigmentBoy/zBot/blob/main/src/playbackmanager.cpp), [resources/](https://github.com/FigmentBoy/zBot/tree/main/resources), [.gitmodules](https://github.com/FigmentBoy/zBot/blob/main/.gitmodules)
- Click Between Frames (CBF) compatibility: `clickbetweenframescompat.cpp` soft-toggles the `syzzi.click_between_frames` mod off while zBot is active and shows a "CBF Detected!" popup. This file is commented out of the build at HEAD (commit `3126e0d`, 2026-08-08). — [src/clickbetweenframescompat.cpp](https://github.com/FigmentBoy/zBot/blob/main/src/clickbetweenframescompat.cpp), [CMakeLists.txt](https://github.com/FigmentBoy/zBot/blob/main/CMakeLists.txt)
- Geode index versions 3.0.0-beta.4 to beta.6 declared `syzzi.click_between_frames` as a "breaking" incompatibility. Later versions drop it. — [Geode API versions](https://api.geode-sdk.org/v1/mods/fig.zbot/versions)

### Inferences
- Noclip, a video renderer, an FPS unlocker, hitboxes and similar features found in other bots are not in the public source. The "Internal Renderer" flag exists but its UI is commented out and nothing reads it, so it looks like an abandoned or planned feature.
- The README calls zBot "free", but replay import (playing back a saved file) is Pro-gated in code. A free user can record a macro and play back only the replay recorded in the current session.

### Gaps
- What the private submodules (zKeyChecker, zClickbot, zPracticeMode) actually do. Their repos return 404 (private), so this could not be verified from code.

## Technical architecture

### Takeaway
zBot is a C++23 Geode mod built with CMake. It uses Geode's `$modify` hooks (not MinHook directly), matcool's gd-imgui-cocos for the UI, and maxnut's GDReplayFormat (libGDR) for files. Inputs are recorded per physics tick, indexed by GD 2.2's `m_gameState.m_currentProgress` tick counter. Determinism comes from forcing a fixed physics delta of `1/tps` and running the needed number of physics steps per rendered frame.

### Cited Findings
- Build: CMake ≥3.21, `CMAKE_CXX_STANDARD 23` (raised from 20 in `3126e0d`), universal macOS binaries (`arm64;x86_64`), and `GEODE_SDK` required via an environment variable. — [CMakeLists.txt](https://github.com/FigmentBoy/zBot/blob/main/CMakeLists.txt)
- Dependencies via CPM:
  - `gh:maxnut/GDReplayFormat#9c32b55…`
  - `gh:matcool/gd-imgui-cocos#b93f08c…`
  - Linked libraries: `imgui-cocos` and `libGDR`, plus `-framework IOKit` on Apple
  - Submodules: `libraries/lodepng`, plus the private `src/zKeyChecker`, `src/zPracticeMode` and `src/zClickbot`
  — [CMakeLists.txt](https://github.com/FigmentBoy/zBot/blob/main/CMakeLists.txt), [.gitmodules](https://github.com/FigmentBoy/zBot/blob/main/.gitmodules)
- Compiled sources at HEAD: gui, keybinds, physicsbypass, playbackmanager, recordmanager, speedhackaudio, `zClickbot/clickbot.cpp` and `zKeyChecker/keychecker.cpp`.
  - Commented out: `clickbetweenframescompat.cpp` and `zPracticeMode/practicemode.cpp`.
  - The GLOB still lists `src/framecounting.cpp`, which was deleted in 2024-11.
  - The top-level `src/practicemode.cpp` (a "simple practice mode implementation for the free version") is not in the source list, so it is not built.
  — [CMakeLists.txt](https://github.com/FigmentBoy/zBot/blob/main/CMakeLists.txt), [src/practicemode.cpp](https://github.com/FigmentBoy/zBot/blob/main/src/practicemode.cpp)
- Hooked game functions at HEAD (all via Geode `$modify`):
  - `GJBaseGameLayer::handleButton(bool down, int button, bool p1)`: recording
  - `GJBaseGameLayer::processCommands(float, bool isHalfTick, bool isLastTick)`: playback injection; the signature gained the two bools for 2.2081
  - `GJBaseGameLayer::update(float)` and `GJBaseGameLayer::getModifiedDelta(float)`: TPS bypass and frame advance
  - `PlayLayer::init`, `resetLevel`, `levelComplete`, `onExit`, `updateVisibility`
  - `CCScheduler::update`: speedhack
  - `FMODAudioEngine::update`: audio pitch
  - `LoadingLayer::init`: ImGui setup
  — [src/recordmanager.cpp](https://github.com/FigmentBoy/zBot/blob/main/src/recordmanager.cpp), [src/playbackmanager.cpp](https://github.com/FigmentBoy/zBot/blob/main/src/playbackmanager.cpp), [src/physicsbypass.cpp](https://github.com/FigmentBoy/zBot/blob/main/src/physicsbypass.cpp), [src/gui.cpp](https://github.com/FigmentBoy/zBot/blob/main/src/gui.cpp), commit [3126e0d](https://github.com/FigmentBoy/zBot/commit/3126e0d51ddcc5a374a3cc6516e9c9720a5e5101)
- Recording: after calling the original `handleButton`, it adds an input at frame `m_gameState.m_currentProgress - 1` with the button id (GD `PlayerButton`: jump/left/right), `down`, and `p2 = !p1 && m_levelSettings->m_twoPlayerMode && m_gameState.m_isDualMode`. Player 2 is therefore recorded only in two-player dual mode. Otherwise both players' inputs are stored as player 1. — [src/recordmanager.cpp](https://github.com/FigmentBoy/zBot/blob/main/src/recordmanager.cpp)
- Playback: in `processCommands`, after the original runs (skipped if `ignoreInput`), every stored input with `frame < m_gameState.m_currentProgress` is replayed with `GJBaseGameLayer::handleButton(input.down, input.button, !input.player2)`. — [src/playbackmanager.cpp](https://github.com/FigmentBoy/zBot/blob/main/src/playbackmanager.cpp)
- The off-by-one convention (record at `progress-1`, play when `frame < progress`, purge `>= frame`) was introduced in commit `216de4d` ("Enforce compatibility with GDR", 2024-11-06). It replaced `<=`/`progress`/`progress+1`, presumably to match other GDR-format bots. — [commit 216de4d](https://github.com/FigmentBoy/zBot/commit/216de4d1f0d2f1df8efc76d9750bacf3bd1385bb)
- TPS bypass, step by step:
  - `GJBaseGameLayer::update(dt)` adds `dt` to `extraTPS` and computes `times = floor(extraTPS / (1/tps))`.
  - It calls the original `update(1/tps)` `times` times, carrying the remainder over to the next frame.
  - It sets `disableRender = true` for all but the last step; `PlayLayer::updateVisibility` returns early while that flag is set.
  - `getModifiedDelta` always returns `1/tps`.
  - Commits "More accurate TPS bypass" (`10919f8`) and "Fix the tps bypass" (`3f1c0d9`) date from 2024-11-06/07.
  — [src/physicsbypass.cpp](https://github.com/FigmentBoy/zBot/blob/main/src/physicsbypass.cpp), [commit 10919f8](https://github.com/FigmentBoy/zBot/commit/10919f8b2faa1e2f4c087c9df2f687d46018a447)
- On playback `resetLevel`, `tps` is set to the replay's stored `framerate`, so playback runs at the recorded TPS. The input indices are then fast-forwarded past inputs before the current progress (the respawn point). — [src/playbackmanager.cpp](https://github.com/FigmentBoy/zBot/blob/main/src/playbackmanager.cpp)
- Practice/respawn handling while recording (`PlayLayer::resetLevel`):
  - Purges all inputs with frame ≥ the current progress.
  - Inserts a synthetic Jump *release* for P1 at the current progress, and for P2 in dual two-player mode.
  - Clears `m_isDashing` on the players.
  This prevents stuck holds and stale dash state after a checkpoint respawn. — [src/recordmanager.cpp](https://github.com/FigmentBoy/zBot/blob/main/src/recordmanager.cpp)
- The unbuilt free `practicemode.cpp` saves and restores only `PlayerObject::m_yVelocity` for both players per checkpoint, using offset/size member pairs from `utils.hpp`. — [src/practicemode.cpp](https://github.com/FigmentBoy/zBot/blob/main/src/practicemode.cpp), [src/utils.hpp](https://github.com/FigmentBoy/zBot/blob/main/src/utils.hpp)
- Older 2023 architecture (GD 2.1 / Geode v1, commit `2262d2a`):
  - Its own frame counter in `framecounting.cpp`, incremented in `PlayLayer::update`.
  - Recording via `PlayerObject::pushButton/releaseButton`.
  - Playback in `PlayLayer::update`, using a map from frame to a list of clicks.
  - The recorded delta came from `CCDirector::getAnimationInterval()` (that is, the FPS), with `CCScheduler::update` forcing a fixed delta.
  - Practice checkpoints stored the frame and the activated objects (a `GameObject::activateObject` hook), plus "smoothFrames" after a respawn.
  — [2023 source at 2262d2a](https://github.com/FigmentBoy/zBot/tree/2262d2a)
- PR #1 by maxnut ("improve practice mode fixes and add reset key", +446/−32, 18 files) was closed unmerged on 2024-11-07. Fig commented: "Most of these are either in the game or in zBot now!" — [PR #1](https://github.com/FigmentBoy/zBot/pull/1)

### Inferences
- In 2.2-era zBot, practice fixes rely mostly on GD 2.2's own checkpoint state saving plus the private zPracticeMode module. That module is not compiled at HEAD (commented out in CMake), so the 2.2081 build may have no extra practice fix beyond the input purge, the synthetic release, and the vanilla checkpoint.
- Because the physics delta is fixed to `1/tps` regardless of render FPS, playback should be independent of FPS ("playback at any framerate"). Correctness still depends on the replay's recorded TPS matching.

### Gaps
- What zKeyChecker does exactly: HWID binding and network validation are implied by the `zError` enum values (`CURL_FAILED_ERROR`, `INVALID_HWID_ERROR`, `KEY_LINKED_DIFFERENT_COMPUTER_ERROR`) and the GUI text "linked to a different computer". The code is private.

## Macro file format

### Takeaway
Current zBot (2024-11 onward) saves `.gdr` files using maxnut's GDReplayFormat. This is a MessagePack-encoded (JSON-fallback) document shared with other GD bots. The legacy `.zbf` binary format from 2023 (GD 2.1 era) was dropped.

### Cited Findings
- `zReplay` extends `gdr::Replay<zReplay, zInput>` with bot info `("zBot", MOD_VERSION)`. `save()` sets `author` to the GJAccountManager username and `duration = lastInput.frame / framerate`. It writes `exportData(false)` (MessagePack) to `<mod save dir>/replays/<name>.gdr`. `fromFile` tries `<name>.gdr`, then the raw filename. — [src/replay.hpp](https://github.com/FigmentBoy/zBot/blob/main/src/replay.hpp)
- GDR fields (pinned lib):
  - Top level: `gameVersion`, `description`, `version` (default 1.0), `duration`, `bot{name,version}`, `level{id,name}`, `author`, `seed`, `coins`, `ldm`, `framerate` (default 240)
  - `inputs[]`, each with `frame` (uint32), `btn` (int), `2p` (bool), `down` (bool)
  - Extension hooks allow extra per-replay and per-input fields
  - Import tries `json::from_msgpack` first, then falls back to `json::parse`
  — [gdr.hpp @9c32b55](https://github.com/maxnut/GDReplayFormat/blob/9c32b5529067901418ea6e4dfbd36437dc8712bc/include/gdr/gdr.hpp)
- zBot sets `levelInfo.id/name`, `name`, and `framerate = tps` when it creates a replay. It does not set `gameVersion`, `seed`, `coins` or `ldm` (left at defaults). — [src/zBot.hpp](https://github.com/FigmentBoy/zBot/blob/main/src/zBot.hpp)
- `#define ZBF_VERSION 3.0f` remains in replay.hpp but is unused at HEAD. — [src/replay.hpp](https://github.com/FigmentBoy/zBot/blob/main/src/replay.hpp)
- Legacy `.zbf` (2023, commit `2262d2a`):
  - Header: float `delta` (seconds per frame), then float `version` (3.0).
  - All P1 records, then all P2 records. Each record is a 4-byte int `frame` followed by two ASCII chars written with `operator<<` on bools: `'1'/'0'` for click/release and `'1'/'0'` for player 1/player 2.
  — [replay.hpp @2262d2a](https://github.com/FigmentBoy/zBot/blob/2262d2a/src/replay.hpp)
- Commit message "Enforce compatibility with GDR" (2024-11-06). — [commit 216de4d](https://github.com/FigmentBoy/zBot/commit/216de4d1f0d2f1df8efc76d9750bacf3bd1385bb)

### Inferences
- Since the format is GDR, `.gdr` macros should load in other GDR-supporting bots and vice versa, provided frame indexing and TPS conventions match. That alignment is what commit 216de4d targeted. zBot does not appear to import legacy `.zbf` files any more (there is no `.zbf` reader at HEAD).
- Issue #14 mentions ".zb", ".zb2" and ".zb3" files. These are not formats in this codebase (likely confusion with other bots or old zBot versions).

### Gaps
- Whether zBot ever shipped a `.zbf` converter. None was found in the git history.

## Supported Geometry Dash versions and platforms

### Takeaway
As of December 2026, the latest is v3.0.0-beta.12 (2026-08-09), targeting GD 2.2081 on Windows and macOS (Intel + ARM) with Geode 5.8.2. There is no Android or iOS build on the Geode index. Fig says support for GD 2.2091 waits on a Geode update.

### Cited Findings
- HEAD mod.json: `"geode": "5.8.2"`, `gd: { win: "2.2081", mac: "2.2081" }`, `version: v3.0.0-beta.12`, `id: fig.zbot`, `early-load: true`, tag `utility`. — [mod.json](https://github.com/FigmentBoy/zBot/blob/main/mod.json)
- Geode index version history (8 listed):

  | Version | Geode | GD (platform) | Downloads | Notes |
  |---|---|---|---|---|
  | 3.0.0-beta.12 | 5.8.2 | 2.2081 (win, mac-intel, mac-arm) | 52,176 | created 2026-08-09 |
  | 3.0.0-beta.10 | 3.9.0 | 2.206 (win only) | 30,237 | |
  | 3.0.0-beta.4 to beta.9 | 3.9.0 | 2.206 (win only) | 555–1,397 each | |

  - Mod total: 180,901 downloads. Index entry created 2024-11-05.
  - Beta.4–10 required `geode.custom-keybinds`. Beta.12 has no dependencies because it uses Geode's built-in keybind settings.
  — [Geode API mod](https://api.geode-sdk.org/v1/mods/fig.zbot), [Geode API versions](https://api.geode-sdk.org/v1/mods/fig.zbot/versions)
- Repo history of GD targets:
  - 2023: Geode v1.0.0 → v1.3.4 (GD 2.1-era; no `gd` field in mod.json)
  - 2024-11-05: GD 2.206 (win/mac/android declared), Geode 3.9.0
  - 2024-11-19: "Update to 2.2074 (geode 4.0.0)", v3.0.0-beta.11 (win/mac 2.2074, android 2.206)
  - 2026-08-08: 2.2081 / Geode 5.8.2, beta.12
  — [commit log](https://github.com/FigmentBoy/zBot/commits/main), [commit f69357c](https://github.com/FigmentBoy/zBot/commit/f69357c)
- Issue #12 ("2.2081 support", opened 2026-03-27) was closed. On 2026-11-05 a user asked for 2.2091. Fig replied: "I can't support a new version until Geode is updated. Please wait for that." — [Issue #12](https://github.com/FigmentBoy/zBot/issues/12)
- Issue #2 (2024-11-06): MacOS support. Fig said it was "coming very soon, just working out some issues with some dependencies that don't cooperate with macos". — [Issue #2](https://github.com/FigmentBoy/zBot/issues/2)
- Android requests are still open with no maintainer reply: #4 (2024-11), #9 (2025-09), #11 (2026-02) and #14 (2026-10). — [Issues](https://github.com/FigmentBoy/zBot/issues)
- The README claims iOS support through camila314's iCreate (an older claim from 2023). — [README.md](https://github.com/FigmentBoy/zBot/blob/main/README.md)

### Inferences
- Beta.11 (2.2074) does not appear in the Geode index listing, so it was probably never published there or was removed. The listed per-version downloads sum to about 87.6k against a 180.9k total, which suggests unlisted or removed versions account for the rest.
- Users stayed on 2.2074 for about 21 months (2024-11 to 2026-08) without an index-listed zBot build.
- The `system("start https://…")` calls in the Upgrade buttons are Windows-only shell commands, so they probably do nothing on macOS.

### Gaps
- Exact GD version for the 2023 Geode-v1 builds. mod.json lacks a `gd` field. Geode v1 was generally associated with GD 2.113, but this repo does not confirm it.

## Project history, activity, and maintenance status

### Takeaway
The repo was created 2023-03-09 and has 77 commits, all by FigmentBoy (sole contributor). Activity came in bursts: 2023-04 to 09, 2024-11, and one 2026-08-08 update. It has 42 stars and 24 forks, is not archived, and its last push was 2026-08-09. It is maintained only in the sense of occasional GD/Geode version bumps.

### Cited Findings
- Repo metadata: created 2023-03-09T06:14:06Z, pushed 2026-08-09T03:41:29Z, 42 stars, 24 forks, 8 open issues, archived=false, language C++, license reported as "Other" (NOASSERTION), no GitHub releases and no tags. — [GitHub API](https://github.com/FigmentBoy/zBot)
- Contributors (git shortlog): FigmentBoy, 75 commits, plus "fig", 2 commits (same noreply email). — [commit history](https://github.com/FigmentBoy/zBot/commits/main)
- Timeline from commits:
  - 2023-03-09: "Initial Commit"
  - 2023-04-28: "Replay Working"
  - 2023-09-10: "Pre-Release"
  - 2023-09-12: cross-platform CI added
  - 2023-09-19: "Beta 1" → "beta 3?"
  - 2023-09-28: aseprite-style license added; key checker hidden
  - 2024-11-05: "Update to 2.206"
  - 2024-11-06: clickbot moved to a submodule; GDR compatibility; TPS bypass rewrite
  - 2024-11-19: "Update to 2.2074 (geode 4.0.0)"
  - 2026-08-08: "2.2081", "update to beta 12 canonically"
  — [commit history](https://github.com/FigmentBoy/zBot/commits/main)
- An earlier repo name appears in merge messages: `FigmentBoy/zBot-Geode`. — [commit 9216449](https://github.com/FigmentBoy/zBot/commit/9216449)
- CI: a GitHub Actions workflow builds Windows and macOS with `geode-sdk/build-geode-mod@main` (Geode SDK nightly), combines the outputs, and uploads an artifact. Checkout uses the secret `ZBOT_GITHUB_PAT` with recursive submodules, which is needed for the private submodules. — [.github/workflows/build.yml](https://github.com/FigmentBoy/zBot/blob/main/.github/workflows/build.yml)
- Version string has been "v3.0.0-beta.N" since 2023. The Geode mod is still in beta numbering at beta.12. — [mod.json](https://github.com/FigmentBoy/zBot/blob/main/mod.json)

### Inferences
- The "v3" numbering implies earlier zBot generations (pre-Geode, GD 2.1 standalone) existed before this repo, but this repo has no record of them.
- Third parties cannot reproduce the full build, because the CI needs private submodules (zKeyChecker is compiled in).

### Gaps
- Pre-2023 zBot history (v1/v2) is not documented in this repo.

## License

### Takeaway
zBot is source-available, not open source. Its EULA is adapted from Aseprite's: personal compile and modify only, with no distribution and no reverse engineering.

### Cited Findings
- LICENSE begins "As seen in https://github.com/aseprite/aseprite" followed by "END-USER LICENSE AGREEMENT FOR ZBOT" with FigmentBoy as Licensor. Key terms:
  - "You may not distribute copies of the SOFTWARE PRODUCT to third parties"
  - No reverse engineering, decompiling or disassembly
  - No rental
  - "You may only compile and modify the source code … for your own personal purpose or to propose a contribution"
  — [LICENSE](https://github.com/FigmentBoy/zBot/blob/main/LICENSE)
- An older README (removed in `3126e0d`, then reverted in `fbeedc8`) said the public source omits zKeyChecker files and that the license "does not permit the distribution of such builds". — [commit 3126e0d](https://github.com/FigmentBoy/zBot/commit/3126e0d51ddcc5a374a3cc6516e9c9720a5e5101)
- GitHub classifies the license as "Other" (NOASSERTION). — [GitHub API](https://github.com/FigmentBoy/zBot)

### Inferences
- The current README (HEAD) has no License section, so the restrictions live only in LICENSE and history.

### Gaps
- None material.

## Installation, usage, hotkeys

### Takeaway
Install through the Geode mod loader (mod id `fig.zbot`). Default hotkeys are B (GUI), V (toggle frame advance) and C (advance one frame), all rebindable in Geode settings. You record or play back from the GUI's radio buttons, and replays live in the mod's save folder under `replays/`.

### Cited Findings
- Keybind settings in mod.json: `gui_toggle` default **B**, `frame_advance` default **V** ("Toggles frame advance"), `advance_frame` default **C** ("Advances the game by one frame (only works when the game is paused)"), all category "universal". There is also a `product_key` string setting (UUID regex). — [mod.json](https://github.com/FigmentBoy/zBot/blob/main/mod.json)
- Keybinds are registered via `listenForKeybindSettingPresses` in `$on_game(Loaded)` and are ignored when ImGui wants keyboard input. — [src/keybinds.cpp](https://github.com/FigmentBoy/zBot/blob/main/src/keybinds.cpp)
- Issue #3, asking what key to press: fig replied "`B`". Issue #7, "how to open": a user replied "press B". — [Issue #3](https://github.com/FigmentBoy/zBot/issues/3), [Issue #7](https://github.com/FigmentBoy/zBot/issues/7)
- Workflow from code:
  1. Pick Record; a new replay is created on level init, named after the level, at the current TPS.
  2. The replay auto-saves on `levelComplete` and on `onExit`, or manually via the button.
  3. To play back, select Playback (needs a current replay) or import by name from the replays folder (Pro).
  4. Change TPS only while disabled or outside a level.
  — [src/recordmanager.cpp](https://github.com/FigmentBoy/zBot/blob/main/src/recordmanager.cpp), [src/gui.cpp](https://github.com/FigmentBoy/zBot/blob/main/src/gui.cpp)
- Support: the fig's shack Discord (about.md) and the community link in mod.json. — [about.md](https://github.com/FigmentBoy/zBot/blob/main/about.md), [mod.json](https://github.com/FigmentBoy/zBot/blob/main/mod.json)

### Inferences
- Several issues (#5, #6, #7, #10 "where to download") come from users who don't know to install via Geode or press B. This suggests the onboarding docs on GitHub are thin. The product site points to a "Manual" for installation errors.

### Gaps
- Contents of the external manual were not fetched.

## Notable issues and limitations

### Takeaway
The issue tracker has 14 items, low-signal and mostly user questions. The recurring themes are Android support (never answered), lag in GD version support, and how to open the mod. The source itself shows some design limits: P2 is recorded only in two-player mode, Pro gating covers replay import, the CBF compat and practice-fix modules are disabled at HEAD, and some code is dead.

### Cited Findings
- Issue list (all states):
  - Open: #2 macOS, #4/#9/#11/#14 Android, #7 how to open, #8 spam, #10 where to download
  - Closed: #3 hotkey question, #5/#6 how to use, #12 2.2081 support
  - PRs #1 (maxnut) and #13 ("Patch 1", 2026-04-25, 3 files) were closed unmerged
  — [Issues](https://github.com/FigmentBoy/zBot/issues?q=), [PR #13](https://github.com/FigmentBoy/zBot/pull/13)
- Click Between Frames interaction: older versions declared CBF breaking. Later, a compat module disabled CBF and warned "Even when disabled in options, playback may be affected". That module is not compiled at HEAD. — [src/clickbetweenframescompat.cpp](https://github.com/FigmentBoy/zBot/blob/main/src/clickbetweenframescompat.cpp), [Geode API versions](https://api.geode-sdk.org/v1/mods/fig.zbot/versions)
- `recordmanager` uses the `m_twoPlayerMode && m_isDualMode` condition, so outside two-player levels any P2-side input is recorded as P1. — [src/recordmanager.cpp](https://github.com/FigmentBoy/zBot/blob/main/src/recordmanager.cpp)
- Replay name fields are limited to 30-char buffers (`char location[30]`, `tempReplayName[30]`). — [src/gui.hpp](https://github.com/FigmentBoy/zBot/blob/main/src/gui.hpp)

### Inferences
- `zReplay::save` writes `gameVersion` without initializing it (gdr's `Replay` doesn't default it). That could put garbage values in exported metadata. This is a minor code observation, not a reported bug.
- `currentReplay` is not initialized in the `zBot` class (raw pointer, no default). It relies on the singleton being heap-allocated with `new zBot()`, which value-initializes only if the class has no user-provided constructor. This is a code-reading observation only.

### Gaps
- Bug reports likely go to Discord rather than GitHub, so GitHub issues under-represent real bugs.
