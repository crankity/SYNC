# Geometry Dash Macro/Replay Bot Ecosystem and zBot's Place in It (as of December 2026)

Research date: 2026-12-01. Relative dates from geode-sdk.org ("4 months ago", "a day ago") are relative to that date. Info about GD 2.11-era tools is marked HISTORICAL.

## What are the main GD bots/macro tools and their status as of late 2026?

### Takeaway
The current game version is GD 2.2091. The live bots are mostly Geode mods: Eclipse Menu's Replay Bot, GDH/ReplayEngine, Silicate, Mega Hack v9 Replay, and zBot 3 (beta). Most of these already target 2.2091. zBot's newest listed build (3.0.0-beta.12) targets 2.2081. xdBot was the most-downloaded standalone bot but has not been updated in about 2 years. Older 2.11 bots (ReplayBot, Echo, TASBot, OmegaBot, yBot, GDMO) are historical or folded into newer tools.

### Cited Findings
**Current game version**
- Mega Hack's store lists v9 as supporting GD 2.2091, 2.2081 and 2.2074, which confirms 2.2091 as the current version — [Absolute store](https://absolllute.com/store/mega-hack)

**zBot (fig / FigmentBoy)**
- Latest Geode release is 3.0.0-beta.12, about 4 months old. It targets GD 2.2081 and needs Geode 5.8.2 or later. Earlier betas (beta.4 to beta.10) targeted 2.206 — [Geode index: fig.zbot](https://geode-sdk.org/mods/fig.zbot)
- Downloads: about 180.9K in total, with 52.1K for beta.12 and 30.2K for beta.10. The listing was created about 2 years ago — [Geode index: fig.zbot](https://geode-sdk.org/mods/fig.zbot)
- The GitHub repo self-describes as "A free cross-platform replay bot" and claims more than 10k users. It has 42 stars, 24 forks, 8 open issues, 77 commits and no GitHub releases. The source is public, but the license forbids redistributing builds, and the zKeyChecker (DRM) files are left out — [GitHub FigmentBoy/zBot](https://github.com/FigmentBoy/zBot)
- A community list calls zBot 3β not open source (an "Asperite EULA"), free with a watermark, with a roughly $4 key and DRM — [CrimsonFork macro-mods list](https://github.com/CrimsonFork/geometry-dash-macro-mods)

**Mega Hack Replay (Absolute)**
- Mega Hack costs $5.99 one-time and includes future updates — [Absolute store](https://absolllute.com/store/mega-hack)
  - v9 (2025) supports GD 2.2091, 2.2081 and 2.2074 on Windows and Android.
  - v8 (2023) supports GD 2.2074, 2.206 and 2.204.
  - v7 supports GD 2.113 (historical).
- Replay is described as "an easy-to-use bot built for accuracy and simplicity." The store also lists Frame Extrapolation, which goes past the 240 TPS limit — [Absolute store](https://absolllute.com/store/mega-hack)

**xdBot (Zilko)**
- Latest version is 2.4.0, about 2 years old, for GD 2.2074 on Windows and Android. It has about 1.75M total downloads, which is by far the highest of the dedicated bots — [Geode index: zilko.xdbot](https://geode-sdk.org/mods/zilko.xdbot)
- Forks exist. For example, PekoBot targets GD 2.2081, is built on xdBot, and supports .gdr — [PekoBot](https://github.com/incRxYT/PekoBot)

**Eclipse Menu (ninXout, Firee, Prevter, maxnut et al.)**
- Version 1.10.2 was released a day before research. It targets GD 2.2091 and has about 8.4M total downloads — [Geode index: eclipse-menu](https://geode-sdk.org/mods/eclipse.eclipse-menu)
- Its Replay Bot uses the GDR2 format and can play back in the editor. The internal recorder needs the FFmpeg API mod. The license is EPL v2.0 (open source) — [Geode index: eclipse-menu](https://geode-sdk.org/mods/eclipse.eclipse-menu)

**GDH / Replay Engine (TobyAdd)**
- Version 5.1.0-beta.7 was released 4 days before research. It targets GD 2.2091 with Geode 6.0.0. The page shows about 770K downloads. The source is on GitLab — [Geode index: tobyadd.gdh](https://geode-sdk.org/mods/tobyadd.gdh)
- A community list gives the license as MIT — [CrimsonFork list](https://github.com/CrimsonFork/geometry-dash-macro-mods)

**Silicate (peony)**
- Version 1.1.4 was released 7 days before research. It targets GD 2.2091, has about 128K downloads, and the listing was created about 8 months ago — [Geode index: peony.silicate](https://geode-sdk.org/mods/peony.silicate)
- A community list says Silicate "most likely" replaced the discontinued OmegaBot 3 — [CrimsonFork list](https://github.com/CrimsonFork/geometry-dash-macro-mods)

**GDMegaOverlay (maxnut)**
- FOSS and physics-based, last on GD 2.204. Its codebase was merged into the Eclipse Menu effort — [CrimsonFork list](https://github.com/CrimsonFork/geometry-dash-macro-mods)

**ZCB3 / ZCB Live (zeozeozeo)**
- A free, Unlicense clickbot (it generates click audio from macros) with a format converter. It also has an in-game Geode version, "ZCB Live." It is not a ZCB "zBot variant" — [GitHub zcb3](https://github.com/zeozeozeo/zcb3)

**HISTORICAL (GD 2.11 era)**
- **ReplayBot (matcool):** FOSS, 2.11, the first bot with an internal renderer — [CrimsonFork list](https://github.com/CrimsonFork/geometry-dash-macro-mods)
- **Echo:** FOSS, 2.11. A 2.2 version was only "planned" — [CrimsonFork list](https://github.com/CrimsonFork/geometry-dash-macro-mods)
- **TASBot:** binary, 2.11 — [CrimsonFork list](https://github.com/CrimsonFork/geometry-dash-macro-mods)
- **OmegaBot 1/2/3:** 2.11 only — [CrimsonFork list](https://github.com/CrimsonFork/geometry-dash-macro-mods)
- **yBot (kepe):** paid at $4/$8, sales halted — [CrimsonFork list](https://github.com/CrimsonFork/geometry-dash-macro-mods)
- An older showcase guideline recommended Mega Hack Replay (paid, in MH v7), OmegaBot (free) and TASBot (free/paid) for 2.1 — [Showcase guideline doc](https://docs.google.com/document/d/196ft5_d-BB88G9FftS4hPPrMEJGIfWdp-j3Y5_hJxfs/export?format=pdf)
- **QOLMod:** a bot was added in v1.2.0 and reportedly removed in v1.3.5 — [CrimsonFork list](https://github.com/CrimsonFork/geometry-dash-macro-mods)

**Click Between Frames (theyareonit)**
- An input-precision mod, not a bot. Its README says "This mod does not work with bots" — [GitHub CBF](https://github.com/theyareonit/Click-Between-Frames)

### Inferences
- As of 1 Dec 2026, zBot's latest listing still targets 2.2081, while Eclipse, GDH, Silicate and Mega Hack v9 already support 2.2091. zBot looks to be lagging the current game version, though a non-listed update can't be ruled out.
- The community list says it "is no longer maintained" (it moved to Codeberg), so its per-bot statuses may be stale.

### Gaps
- No primary source found for a Mega Hack v8 vs v9 Replay feature breakdown, or for Echo/TASBot/ReplayBot 2.2 ports. These appear to be abandoned.
- Could not verify zBot's exact current key price from fig's own site. $4 comes from a third-party list.

## For each: open source or paid, supported versions, features, macro format and conversion tools

### Takeaway
Free or open-source Geode bots (Eclipse, GDH, xdBot, Silicate) now cover recording, frame stepping, rendering and trajectory. That narrows the paid niche to Mega Hack ($5.99) and zBot's optional watermark-removal key. GDR/GDR2 has become the de facto common format. ZCB3 converts among 40+ formats, including zBot's .zbf.

### Cited Findings
**zBot**
- Free, but the free version shows a watermark. A key bought from fig's site removes it — [Geode: fig.zbot](https://geode-sdk.org/mods/fig.zbot)
- Features: practice fixes, a built-in speedhack, frame advance, real-time playback at any framerate, and cross-platform macro sharing (Windows, Mac and iOS via iCreate). It claims to keep "vanilla playback physics" — [Geode: fig.zbot](https://geode-sdk.org/mods/fig.zbot); [about.md](https://github.com/FigmentBoy/zBot/blob/main/about.md)
- Format: zBot Frame Replay (.zbf) is supported by ZCB3 — [ZCB3](https://github.com/zeozeozeo/zcb3) (via search snippet)
- The zBot page lists no renderer or clickbot features — [Geode: fig.zbot](https://geode-sdk.org/mods/fig.zbot)

**xdBot**
- Free, with Ko-fi donations — [Geode: xdbot](https://geode-sdk.org/mods/zilko.xdbot)
- Features: renderer with audio, clickbot and autoclicker, frame stepper, practice fixes, seed modifier, noclip, trajectory, speedhack, and TPS bypass (added in 2.3.0) — [Geode: xdbot](https://geode-sdk.org/mods/zilko.xdbot)
- Formats: saves .gdr and .gdr.json, and imports .xd — [Geode: xdbot](https://geode-sdk.org/mods/zilko.xdbot)
- A TAS hub notes that xdBot's frame fix option changes physics, so it is unsuitable for true platformer TAS — [TAS project](https://shadowyzephyr.github.io/tas-project)

**Mega Hack Replay**
- Paid, $5.99 — [Absolute store](https://absolllute.com/store/mega-hack)
- Uses .gdr and .gdr.json. It shows precise X/Y position and velocity, displays triggers, and handles RNG. Downsides: manual saving, macros that sometimes break on hard levels, and bugs — [TAS project](https://shadowyzephyr.github.io/tas-project)
- A list notes GDR1, frame advance and autoclicker, but no macro editor — [CrimsonFork list](https://github.com/CrimsonFork/geometry-dash-macro-mods)

**Eclipse Menu**
- Free and open source (EPL-2.0) — [Geode: eclipse](https://geode-sdk.org/mods/eclipse.eclipse-menu)
- Replay Bot uses GDR2. It plays back in the editor, auto-disables "Superb Input Precision" when needed, and has an internal recorder via FFmpeg API — [Geode: eclipse](https://geode-sdk.org/mods/eclipse.eclipse-menu)

**GDH Replay Engine**
- Free with a public source — [Geode: GDH](https://geode-sdk.org/mods/tobyadd.gdh)
- Features: REv3/REv4 macros (with a REv3 to REv4 converter), a macro editor (PC-only), a frame stepper with backward stepping, a straight-fly bot, a recorder, and an experimental "Macro Buff" — [Geode: GDH](https://geode-sdk.org/mods/tobyadd.gdh)

**Silicate**
- Features: .slc format (slc3, which still loads slc2), an FFmpeg renderer with shaders and SFX, trajectory preview, and intentional-death/multi-attempt replays — [Geode: Silicate](https://geode-sdk.org/mods/peony.silicate)
- The source is at git.puppy.lgbt. Price is not stated — [Geode: Silicate](https://geode-sdk.org/mods/peony.silicate)
- A list (possibly outdated) called it proprietary — [CrimsonFork list](https://github.com/CrimsonFork/geometry-dash-macro-mods)

**Conversion tools**
- **ZCB3:** reads 40+ formats, including Mega Hack, TASbot, zBot, OmegaBot, yBot, Echo, osu! .osr, GDMO, ReplayEngine, Silicate and ToastyReplay. The web version has a converter. It also offers ClickpackDB, with 700+ clickpacks — [ZCB3](https://github.com/zeozeozeo/zcb3)
- The TAS hub accepts only .ybot or .gdr macros and converts yBot to .gdr with a separate .exe tool — [TAS project](https://shadowyzephyr.github.io/tas-project)
- PekoBot reads xdBot's native format and .gdr — [PekoBot](https://github.com/incRxYT/PekoBot)

### Inferences
- zBot's differentiators are cross-platform sharing (macOS and iOS) and a vanilla-physics accuracy claim. On features (rendering, clickbot, editor) it now trails the free open-source alternatives.
- zBot uses its own format (.zbf), while xdBot, Mega Hack and Eclipse converge on GDR. Moving zBot macros elsewhere likely requires ZCB3-style conversion. ZCB3 is confirmed to read .zbf, but it was not verified whether it writes .zbf.

### Gaps
- The exact zBot .zbf specification was not found.
- Whether ZCB3 or other tools output to .zbf was not confirmed.
- No independent accuracy benchmark comparing bots was found.

## Community reception of zBot

### Takeaway
Hard data is limited to download counts and the developer's own claims. zBot has about 181K Geode downloads, versus roughly 1.75M for xdBot, 770K for GDH and 8.4M for Eclipse (an all-in-one menu). Its GitHub has 42 stars. No Reddit threads, reviews or showcase videos specifically about zBot surfaced in searches.

### Cited Findings
- zBot claims "over 10k users" and to be "one of the most popular GD mods" (this is a self-claim) — [GitHub zBot](https://github.com/FigmentBoy/zBot)
- Geode downloads (as of research date):
  - zBot about 180.9K — [Geode zBot](https://geode-sdk.org/mods/fig.zbot)
  - xdBot about 1.75M — [Geode xdBot](https://geode-sdk.org/mods/zilko.xdbot)
  - GDH about 770K — [Geode GDH](https://geode-sdk.org/mods/tobyadd.gdh)
  - Silicate about 128K in 8 months — [Geode Silicate](https://geode-sdk.org/mods/peony.silicate)
  - Eclipse about 8.4M — [Geode Eclipse](https://geode-sdk.org/mods/eclipse.eclipse-menu)
- Support runs through fig's Discord ("fig's shack") — [about.md](https://github.com/FigmentBoy/zBot/blob/main/about.md)
- zBot is not mentioned on the TAS hub, which accepts yBot and Mega Hack Replay macros only — [TAS project](https://shadowyzephyr.github.io/tas-project)
- A community list notes zBot's DRM and closed EULA, a common point of contention in the FOSS-leaning modding community — [CrimsonFork list](https://github.com/CrimsonFork/geometry-dash-macro-mods)

### Inferences
- zBot is a mid-tier choice by downloads. It is ahead of newer Silicate in absolute numbers but an order of magnitude behind xdBot.
- Plausible reasons users choose other bots (inferred, not sourced): the watermark and paid key versus fully free alternatives, the closed license and DRM, slower version updates, and no built-in renderer or clickbot.
- Plausible reasons users choose zBot (inferred from listed features): Mac and iOS support, and the vanilla-physics accuracy claim.

### Gaps
- No Reddit, YouTube or Discord reception data was retrievable. The search tool returned no r/geometrydash zBot threads.
- No verified extreme-demon showcase videos citing zBot were found.
- Reasons people chose or abandoned zBot are not sourced. Treat the inferences above as hypotheses.

## Community and leaderboard rules about bots

### Takeaway
Pointercrate (the main Demonlist) prohibits any hack not on its allowed-hacks spreadsheet. It bans players who post hacked records as legitimate. It enforces anti-macro evidence through mandatory raw footage with isolated click audio. Bots remain accepted for showcases and TAS projects, which are explicitly separate from legitimate records.

### Cited Findings
**Pointercrate rules**
- "Players should assume that any hack that is not on this list is not allowed." The allowed list is a spreadsheet — [Pointercrate misc guidelines](https://www.pointercrate.com/guidelines/miscellaneous)
- Posting hacked records as legitimate leads to a ban from the stats viewer. Continued hacking brings longer or permanent bans — [Pointercrate guidelines](https://pointercrate.com/guidelines/) (via search summary)
- Hacks may not be toggled mid-attempt to change difficulty. Mega Hack and Geode users face additional requirements — [Pointercrate guidelines](https://pointercrate.com/guidelines/index)
- Raw footage is required: 30+ FPS, on Google Drive, with an isolated click audio track. Records without audible clicks are rejected. Audacity may not be used for click recording. Livestreams are no longer accepted as raw footage (v3.0) — [Pointercrate guidelines](https://pointercrate.com/guidelines/index); [misc](https://www.pointercrate.com/guidelines/miscellaneous)
- Pointercrate v3.0 rules: CBF blockers can be removed from levels, and gameplay that is naturally harder with CBF cannot be altered. The FPS cap was removed for 2.2+. Mega Hack v7+ users need the in-mod FPS counter — [Pointercrate guidelines](https://pointercrate.com/guidelines/index)
- A Pointercrate-related blacklist spreadsheet has a "botters / macro users" column — [Spreadsheet](https://docs.google.com/spreadsheets/d/1KLSKQ-W6GyPfyRSa5gjNW2ee8xAjxtG9_BI9o98UqBc) (via search snippet; unverified provenance)

**Other lists and uses**
- CBF's own README warns that not all lists that allow CBF accept its physics bypass — [CBF](https://github.com/theyareonit/Click-Between-Frames)
- A GDDP-related doc says records made with a Click Emulation Mod are denied — [Google doc](https://docs.google.com/document/d/1-Lh8ktS83PtvNtB-IJQ_oSFU_DnBpMvYDFmbZptjPOA/export?format=pdf) (unofficial copy)
- TAS legitimate use: the TAS hub accepts bot runs if they beat the platformer world record or show a skip or swag route impossible for humans. Showcases should "model how a human might play" — [TAS project](https://shadowyzephyr.github.io/tas-project)
- The xdBot listing itself says it is "intended for showcases" — [Geode xdBot](https://geode-sdk.org/mods/zilko.xdbot) (via search snippet)

### Inferences
- Click-audio and raw-footage requirements are the main practical anti-macro detection mechanism. No automated cheat detection was found. Macro playback produces no physical clicks, so bot runs can't satisfy the click-audio requirement without faking it.

### Gaps
- Did not retrieve AREDL, Demonlist.org or RobTop's own moderation stance.
- Pointercrate's "Player Bans" section text was not retrievable.
- The allowed-hacks spreadsheet contents (for example, whether CBF or specific mods are allowed) were not read.

## Did RobTop's 2.2 changes affect bots like zBot?

### Takeaway
Yes. 2.2 changed physics and input handling, which broke almost all 2.11 bots. Many (Echo, TASBot, ReplayBot, OmegaBot, yBot) never returned, and Geode-based bots took over. 2.2's 240 TPS physics and vanilla click-between-frames (2.208) also had effects: bots need TPS bypasses or extrapolation for higher rates, must disable vanilla input-precision features during playback, and CBF does not work with bots. zBot was rebuilt as zBot 3 on Geode and has tracked GD versions with some lag (2.206, then 2.2081).

### Cited Findings
- Geometry Dash 2.2 "has made most of these mods not work anymore" — [search summary of a GitHub list](https://github.com/CrimsonFork/geometry-dash-macro-mods) (quote surfaced via search snippet; the exact repo is uncertain)
- Echo's 2.2 version was only "planned." TASBot, OmegaBot and ReplayBot are listed for 2.11 only — [CrimsonFork list](https://github.com/CrimsonFork/geometry-dash-macro-mods)
- Mega Hack advertises Frame Extrapolation to exceed "Geometry Dash's 240 TPS limit" — [Absolute store](https://absolllute.com/store/mega-hack)
- xdBot added a TPS Bypass in 2.3.0 — [Geode xdBot](https://geode-sdk.org/mods/zilko.xdbot)
- A community page reportedly hosts an article titled "60tps in 2.2 is a Lie" — [CrimsonFork list](https://github.com/CrimsonFork/geometry-dash-macro-mods)
- Click Between Frames:
  - GD 2.208 reportedly added click-between-frames as a vanilla option — [vortexgaming.io post](https://vortexgaming.io/en/postdetail/646513) (secondary source)
  - The CBF mod now "just uses the vanilla game's input handling" and "does not work with bots" — [CBF](https://github.com/theyareonit/Click-Between-Frames)
- Eclipse's Replay Bot "automatically disables Superb Input Precision when needed." This suggests that the 2.2091-era vanilla input-precision option conflicts with macro playback — [Geode Eclipse](https://geode-sdk.org/mods/eclipse.eclipse-menu)
- zBot version history on Geode: 3.0.0 betas targeted 2.206 (Geode 3.9.0), then beta.12 targeted 2.2081 (Geode 5.8.2). No 2.2091 build is listed — [Geode zBot](https://geode-sdk.org/mods/fig.zbot)
- The TAS hub warns that macros not made on the latest version are likely broken. Version bumps invalidate existing macros — [TAS project](https://shadowyzephyr.github.io/tas-project)

### Inferences
- zBot's claim of "vanilla playback physics" matters more after 2.2. Several competitors (xdBot's frame fix, TPS bypass) alter physics, which hurts TAS and accuracy credibility.
- Each GD update (2.206, 2.2074, 2.2081, 2.2091) forces bot updates and can break old macros. zBot's slower update cadence is a practical disadvantage today.

### Gaps
- No zBot changelog explains what changed for 2.2, or whether its frame and TPS handling supports more than 240 TPS.
- No primary RobTop source on "Superb Input Precision" (2.2091) was found. Its existence is inferred from the Eclipse Menu listing.
