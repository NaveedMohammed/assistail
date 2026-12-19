<p align="center">
  <img src="assets/icon.png" width="96" alt="Assistail icon">
</p>

<h1 align="center">Assistail</h1>
<p align="center"><b>An assistant with a tail.</b><br>
A bright-eyed, bushy-tailed coding partner that lives on your Windows taskbar and chats with you through <a href="https://claude.com/claude-code">Claude Code</a>.</p>

<p align="center">
  <a href="https://github.com/NaveedMohammed/assistail/releases/latest"><img src="https://img.shields.io/github/v/release/NaveedMohammed/assistail?label=release&color=e8833a" alt="Latest release"></a>
  <a href="https://github.com/NaveedMohammed/assistail/releases"><img src="https://img.shields.io/github/downloads/NaveedMohammed/assistail/total?color=e8833a" alt="Downloads"></a>
  <a href="LICENSE"><img src="https://img.shields.io/github/license/NaveedMohammed/assistail?color=e8833a" alt="License: MIT"></a>
  <img src="https://img.shields.io/badge/platform-Windows%2010%20%7C%2011-0078d4" alt="Windows 10 | 11">
</p>

<p align="center"><img src="docs/demo.gif" width="640" alt="Demo: the lion sits on the taskbar, opens a chat, answers a question, plays with a butterfly and does tricks"></p>

> **Unofficial project.** Assistail is a free, community-made companion for Claude Code. It is not affiliated with,
> endorsed by, or sponsored by Anthropic. "Claude" and "Claude Code" are trademarks of Anthropic, PBC.

## What it does

- 🦁 **A 3D cartoon buddy on your taskbar**: a curly-maned lion who breathes, blinks, naps and reacts. You name him on first launch.
- 💬 **Click to chat**: a chat box opens beside him and answers stream in from Claude, through your own Claude Code login (no API key).
- 🎩 **Tricks and quirks**: head shake, jump, stretch & yawn, tail chase, wave, roar, strolls, chasing your pointer, and playing with a butterfly 🦋. Pick them from the right-click menu, cycle them with a hotkey, or let him do them on his own when idle.
- 🗨️ **Speech bubble**: make him say anything, or let him chat a little on his own.
- 📂 **"Open Claude Code here"**: in the Explorer right-click menu, the buddy's menu and the chat window.
- 🧭 **Ask him to open folders**: type `open claude in my-app`, `open claude in the folder in D drive named reports` or `switch to downloads`. He finds the folder (with clickable choices if there are several) and opens Claude Code there.
- 📂 **Ask about a folder's files**: after `switch to my-app`, ask "what does this project do?". The chat can read (never change) files in its folder.
- 🔔 **Claude Code alerts**: when a Claude Code session finishes or needs your permission, he tells you in a bubble ("Done! ✅ my-app"). Click him to jump to that terminal. One click sets up the hooks (and one click removes them).
- 📎 **Ask about anything**: drop a file on him (a log, a screenshot, a PDF), press `Ctrl+Shift+Alt+V` to ask about what you copied, or `Ctrl+Shift+Alt+S` to snip part of the screen and ask about it.
- 🍅 **Extras** (optional packs): a Pomodoro focus timer (he keeps quiet while you focus and naps during breaks), stretch, water and eye-break reminders, and an end-of-day nudge with what you got done. Reminders count only active time, wait while you're in full screen or do-not-disturb, and can be snoozed. Packs are plain JSON (no code), installed from the built-in store (*Extras → Get more extras…*), which is a signed catalog on GitHub: [assistail-extras](https://github.com/NaveedMohammed/assistail-extras).
- 🥣 **Claude Code usage** (optional pack): a food bowl beside your buddy empties as you use your Claude Code 5-hour limit, with colours and icons (✓ ▲ !). Hover it for both limits and when they reset; click it for the Usage window: whether to start a new session, 30 days of tokens, every session with its context and tokens (resume it in one click), suggestions from your own use, and tips for features you haven't tried. Your buddy speaks up only near the limit. It reads Claude Code's status line (your own status line keeps working) and the session files on your PC.
- 🌦 **Weather** (optional pack): your buddy feels the local weather. He basks in the sun, wraps up in a blanket when it's cold or snowing, and pops an umbrella when it rains (in a soft patch of rain around him, with drips off the umbrella). A small icon beside him shows the sky; hover it for the next few hours, click it for the forecast. Now and then a tip: a walk on a nice day after a long sit, rain on the way, strong sun. You pick your town once; only its rounded position goes to [Open-Meteo.com](https://open-meteo.com/), about every 30 minutes.
- 🐱 **More buddies**: swap the lion for another buddy from *Buddy → Get more buddies…*. The first is a calico kitten with a plaid cloth tied on his paw: he tries to pull it off (sometimes he manages, then you can chase him with it and put it back on), and he licks your pointer when you hold it near his face. Buddies are signed packs from the same catalog, installed only from it.
- ✨ **Showcase**: show someone everything he can do. A board of buttons (tricks, play, Claude alerts, reminders, the usage bowl, the weather, buddies) plays each feature on demand, or *Play the tour* runs the highlights with a caption each (about two minutes). It's all pretend: nothing is sent or saved, and he's back exactly as he was when you close it. Right-click → *Showcase…*, Settings → *Show me everything*, or `Ctrl+Shift+Alt+D`.
- ⌨️ **Shortcuts**: `Ctrl+Alt+Space` to chat, `Ctrl+Alt+T` for the next trick, plus the clipboard, snip and showcase shortcuts. All can be changed in Settings.
- ⚙️ **Settings window** with everything in one place, and **automatic updates** (a daily check on GitHub, always asks first, can be turned off).
- 🔋 **Light on battery**: about 1% of one CPU core when active, less when idle, and zero while the PC is locked or the screen is off.

More animals are planned. The app is built to host different buddies.

<p align="center"><img src="docs/cat.gif" width="260" alt="The calico cat buddy waving with the plaid cloth tied on his paw"><br><sub>The calico cat, the first extra buddy</sub></p>

## Install

1. Download the latest **`Assistail-x.y.z.zip`** from the [Releases](../../releases) page and unzip it.
2. Double-click **`Install.cmd`**. No admin rights needed.
   The app isn't code-signed, so Windows may show *"Windows protected your PC"*: click **More info → Run anyway**.
3. Your buddy appears on the taskbar and asks for a name.

**Requirements:** Windows 10/11 (64-bit), the [Claude Code](https://claude.com/claude-code) CLI, installed and signed in
(run `claude` once in a terminal), and Microsoft's free [.NET 8 Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/8.0)
(the installer offers to install it if it's missing). After that, Assistail updates itself.

The full user guide (`Assistail Guide.html`) is included in the zip and opens from the buddy's right-click menu.

## Using it

| To… | Do this |
|---|---|
| Chat | Click the buddy, or press `Ctrl+Alt+Space` |
| Options | Right-click the buddy (or the tray icon) |
| Move him | Drag him along the taskbar |
| A trick | Right-click → Tricks, or press `Ctrl+Alt+T` (each press = next trick) |
| Make him talk | Right-click → Make … say something… |
| Send away / call back | Right-click, or type `go away` / `come back` in the chat |
| Claude Code in a folder | Right-click inside a folder in Explorer → *Open Claude Code here*, type `open claude in <folder name or path>` in the chat, or drop the folder on the buddy |
| Ask about a file | Drop it on the buddy (or on the chat), or 📎 in the chat |
| Ask about the clipboard / a screen area | `Ctrl+Shift+Alt+V` / `Ctrl+Shift+Alt+S` |
| Claude Code alerts | Right-click → *Claude Code alerts* → *Set up…* |
| Show off everything | Right-click → *Showcase…*, or `Ctrl+Shift+Alt+D` |
| All settings | Right-click → *Settings…* |

## Privacy

Chat messages go through your local Claude Code CLI to Anthropic, using your own account, exactly as if you typed them
into Claude Code. Assistail has no servers and collects nothing. The only other network call is the once-a-day update
check against this repository's GitHub releases, which carries no personal data and can be turned off in Settings.
Settings and a small log stay on your PC in `%LOCALAPPDATA%\Assistail`. Uninstalling removes everything it added,
including the alert hooks and the usage pack's status line in Claude Code's settings. The usage pack reads Claude Code's
session files on your PC and keeps only counts (tokens, models, tool names, titles) in `%LOCALAPPDATA%\Assistail\usage`; with its
tips switched on it downloads Claude Code's public changelog once a week and asks Claude (through your Claude Code, a tiny bit of
your quota at most) to pick tips from it. The weather pack, if you turn it on and agree, sends the position of the town you
picked (rounded to about 10 km) to Open-Meteo.com every 30 minutes and caches the reply in `%LOCALAPPDATA%\Assistail\weather.json`;
removing the pack forgets the town and deletes the cache. Weather data by [Open-Meteo.com](https://open-meteo.com/) (CC BY 4.0).

## Building from source

Requires the .NET 8 SDK on Windows.

```powershell
dotnet build app -c Release          # dev build: app\bin\Release\net8.0-windows\Assistail.exe
dotnet test tests/Assistail.Tests    # unit tests (they use temp folders, never your settings)
.\build-package.ps1                  # release zip + .sha256 -> release\Assistail-<version>.zip (needs the .NET 8 Desktop Runtime)
```

GitHub Actions builds and tests every push (`.github/workflows/ci.yml`). Releases are built by `.github/workflows/release.yml`: bump `<Version>` in `app/Assistail.csproj`, optionally
add notes in `release-notes/vX.Y.Z.md`, then push a tag `vX.Y.Z`. The workflow checks the tag against the version, builds the
zip on a clean Windows machine (after running the tests) and attaches it (with its `.sha256`) to a **draft** release, which is published by hand.

### The art

The buddy is built procedurally in [Blender](https://www.blender.org/) 4.5 with Python scripts, so no third-party models are used.
Rendered frames are committed in `assets/lion`, so you only need Blender to change the art.

```powershell
$B = "<path to>\blender.exe"
& $B -b --factory-startup -P tools/procedural_lion.py -- '{"out": "C:/temp/lion.png", "curl_style": "poofy"}'   # a still
& $B -b --factory-startup -P tools/animate_lion.py -- '{"state": "idle", "outdir": "design/anim"}'               # one animation
.\tools\build_lion_assets.ps1                                                                                  # compress frames into assets/lion
```

`design/chosen.json` holds the approved look (fur, mane, head and ear sizes). Animation states: idle, hover, thinking,
talking, happy, dragged, landing, sleep, turn, stand_up, walk, shake_head, jump, stretch_yawn, tail_chase, wave,
look_roar, look_up, swat, plus `tools/butterfly.py`. `build_lion_assets.ps1` runs `tools/FrameQuantizer`, which turns the
rendered 32-bit frames into 256-colour PNGs (one palette per animation), about five times smaller.

### Project layout

| Path | What's there |
|---|---|
| `app/App.xaml.cs` | Startup, hotkeys, wiring |
| `app/LionWindow.cs` | The buddy: animation state machine, tricks, quirks, drag, leave/return, power saving |
| `app/LayeredSurface.cs` | Native per-pixel-alpha window used for the buddy and the butterfly |
| `app/ChatWindow.xaml(.cs)` / `ClaudeCli.cs` | Chat UI and the `claude -p --output-format stream-json` bridge |
| `app/Attachments.cs`, `DropTarget.cs` | Files, clipboard and screen snips attached to a chat; drag and drop onto the buddy |
| `app/ClaudeHooks.cs`, `AlertCenter.cs` | Claude Code alerts: the `--notify` hook helper, the named pipe, installing/removing the hooks, the alert queue |
| `app/Usage/` | Claude Code usage pack: status line bridge, usage store, the bowl and hover card, the Usage window, transcript reader, suggestions and tips |
| `app/Weather/` | Weather pack: the rules (WMO codes → scene, tips, the morning line, the time-zone guess), Open-Meteo client and cache, the icon and rain/snow/mist windows, the hover card, the town picker |
| `tools/weather_props.py`, `animate_weather.py` | The weather poses for both buddies (bask, blanket, umbrella, squint) and the umbrella's canopy outline the rain stops on |
| `app/Extras/` | Extras packs: the pack format and validation (`PackModel.cs`), the reminder/routine engine, the paw overlay (sign and boop), the store (`ExtrasStore.cs`: signed index, SHA-256 checked downloads), the Extras menu and window |
| `app/Buddy.cs`, `app/BuddyInstaller.cs` | Buddies (B1): the built-in lion or an installed buddy pack (frames, manifest, traits), PNG checks before decoding, and the installer that validates every file of a pack in a staging folder |
| `tools/stylized_cat.py`, `animate_cat.py`, `cat_paw.py`, `render_cat_anims.ps1`, `build_cat_pack.ps1` | The cat buddy: model, animations (same state names as the lion, plus the cloth and lick states), paw reminders, rendering and the pack zip |
| `tools/ExtrasCatalog/` | Builds and signs the extras catalog (the [assistail-extras](https://github.com/NaveedMohammed/assistail-extras) repo); `check` validates packs with the app's own rules |
| `tools/paw.py`, `animate_paw.py`, `build_paw_assets.ps1` | The paw for the sign and boop reminders |
| `app/UpdateService.cs` | Update check (GitHub Releases), download, SHA-256 check, quiet install |
| `app/TrayIcon.cs`, `SettingsWindow`, `NameDialog`, `SpeechBubble` | Menu, settings window, dialogs, speech bubble |
| `installer/` | Install/uninstall scripts and the user guide |
| `tools/` | Blender art pipeline, icon scripts |

Testing aids: set `ASSISTAIL_TRICK=butterfly` (or `say:Hello`, `settings`, `clip`, `snip`, `drop:C:\path\file.log`,
`chat:question`, `update-dryrun`, `extra:pomodoro` (fire a pack now), `extras` / `extras:available` / `extras:updates` (open the Extras window), `extra:stretch@5` (fire a pack at an attention level), `extras-check` (look for pack updates now), or a comma list) to run actions at startup,
`ASSISTAIL_BUDDY=cat` to start with an installed buddy (without changing the settings), tricks `buddy:cat` (switch), `store-buddy:cat` (install from the catalog and switch), `untie_success` / `untie_giveup` (the cat's untie with a fixed outcome),
`ASSISTAIL_USAGE=84` (or `100`, `94,stale`, `none`, `refill`) to fake the usage numbers, tricks `usage` / `usage-card` / `usage-alert` / `usage-refill`,
`ASSISTAIL_WEATHER=rain` (or `sun`, `cold`, `snow`, `fog`, `thunder`, `cloudy`, `partly`, `night`, `rainbow`) for made-up weather with no network, and the trick `weather:<same>` to switch it,
`ASSISTAIL_EXTRAS_SPEED=60` to make an extras "minute" one second, `ASSISTAIL_EXTRAS_CATALOG=D:\path\to\assistail-extras` to use a local copy of the catalog, `ASSISTAIL_PROFILE=1` to log render timings,
and `ASSISTAIL_VERSION=2.0.0` to pretend to be an older version. `Assistail.exe --test-hooks install|remove|state`
(with `CLAUDE_CONFIG_DIR` pointing at a scratch folder) exercises the hook installer, and `--test-statusline install|remove` the status line.

## License

[MIT](LICENSE)
