# SYNC
A single-lane timing guide for Geometry Dash with falling-circle cues, practice-mode recording, customizable visuals, and a live click countdown.

SYNC works like a one-lane osu!mania. Circles fall down a lane and land inside the ring at the bottom exactly when you need to click. Every click is judged PERFECT / GREAT / GOOD / MEH / MISS, with early/late in milliseconds, combo and accuracy. **It never clicks for you.** It only shows timing and grades your own clicks.

The SYNC window is **hidden from screen capture**, so OBS, Discord screen share, TikTok LIVE Studio, Game Bar, Snipping Tool and similar tools don't record it.

## How it fits together

```
Geometry Dash + SYNC Bridge (Geode mod)  --shared memory-->  SYNC.exe (capture-hidden overlay)
   physics tick, level, practice/death,                       falling circles, judgements,
   your own clicks (read-only)                                charts, recording, import
```

- **SYNC Bridge** (`bridge/`) is a small read-only Geode mod for GD 2.2091. It shares the game's physics tick (`m_currentProgress`, 240 per second), the level, practice/pause/death state and your own button presses. It never presses buttons or changes gameplay.
- **SYNC.exe** (`src/`) is the overlay. It runs as a separate window, because anything drawn inside GD's own window would show up in recordings.

Timing works the way zBot's does: every click is keyed to the physics tick, not to wall-clock time, so charts line up exactly across attempts, checkpoints and FPS settings.

## Getting charts

A chart is the list of click times for one level. They're stored in `%APPDATA%\SYNC\charts`.

1. **Record one yourself.** Play the level (practice mode works) and finish it. Like zBot, SYNC throws away any clicks after each respawn point, so a practice run with checkpoints becomes one clean timeline. The first clear becomes the chart. Later clears can replace it from Settings > *Use last clear as chart*.
2. **Import a macro.** Drag a `.gdr` replay (zBot 3, xdBot and other GDR v1 bots, in MessagePack or JSON) onto the lane.

## Install

1. Build or download `SYNC.exe` (see below). It's a single file with nothing to install. It needs Windows 10 2004+ or Windows 11.
2. Install the **SYNC Bridge** mod. Get the `.geode` file from the latest successful *Build SYNC Bridge* run under the repo's **Actions** tab (artifact `sync-bridge`), and put it in Geometry Dash's `geode/mods` folder.
3. Run GD **windowed or borderless**, start `SYNC.exe`, and open a level.

## Controls

- **⚙** (top right): settings. Capture protection, always on top, practice-only mode, scroll speed, visual offset, opacity, demo, and chart management.
- Drag the lane to move it. Drag the bottom-right corner to resize.
- **Ctrl+Shift+H**: show or hide the window.
- **Ctrl+Shift+P**: turn capture protection on or off.
- **Demo**: try the lane without the game, using Space / Z / X.
- Command line: `--demo` starts the demo, and `--visible` starts with capture protection off (for screenshots and tutorials).

## Build

```
build.cmd
```

This builds `build\SYNC.exe` with the C# compiler that ships with .NET Framework 4.x. The bridge mod is built by GitHub Actions (`.github/workflows/bridge.yml`) using the Geode SDK.

## Fair play

SYNC is a practice tool. Leaderboards such as Pointercrate don't allow live input aids ("Live Markers") on submitted records, and hiding a tool you used counts against you. Turn SYNC off, or use *Only show in practice mode*, for any run you plan to submit.

## Limits

- Capture hiding can't beat a phone camera pointed at the screen or an HDMI capture card.
- The overlay can't sit over GD in exclusive fullscreen.
- Only player 1's jump button is used (one lane).
