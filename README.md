# SYNC
A single-lane timing guide for Geometry Dash with falling-circle cues, practice-mode recording, customizable visuals, and a live click countdown.

## Screen-proof window

`src/ScreenProof.cs` is a small always-on-top window that does not show up in screen captures. It uses the Windows `SetWindowDisplayAffinity(WDA_EXCLUDEFROMCAPTURE)` API, so OBS, Discord screen share, TikTok LIVE Studio, Game Bar, Snipping Tool, PrintScreen and other compositor-based capture tools show whatever is behind it instead of the window.

### Download

Get `SYNC.exe` from the [Releases page](https://github.com/crankity/SYNC/releases) and double-click it. It's a single 11 KB file with nothing to install. It runs on Windows 10 (2004+) and Windows 11, which already include the .NET Framework 4.x it needs.

### Build and run

```
build.cmd
build\SYNC.exe
```

You don't need to install anything: it builds with the C# compiler that comes with .NET Framework 4.x on Windows.

### Controls

- **Ctrl+Shift+H**: show or hide the window
- **Ctrl+Shift+P**: turn capture protection on or off
- Drag the title bar to move it. There are also opacity and always-on-top controls.

### Limits

- Needs Windows 10 version 2004 or newer. On older builds it falls back to showing a black box in captures.
- It can't hide from a phone camera pointed at the screen or from an HDMI capture card, because those record the physical display output.
- Popups or dialogs opened from the window must set the same affinity themselves to stay hidden.
