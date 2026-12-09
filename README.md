![Skald - Interactive Fiction Interpreter](assets/banner.png)

# Skald
Skald Z-Machine Interpreter for Z-Machine Standard 1.1

## About
In the Viking Age, a skald was a court poet and storyteller who kept sagas, heroic deeds, and history alive through oral
tradition - long before any of it was written down. Like its namesake, Skald reads stories crafted by others and brings
them to life on screen. The name also pays quiet tribute to Infocom's interactive text adventures, works of craft that
deserve to be heard again.

## Features
- Plays Infocom games and modern Inform games for the Z-Machine
- Two interfaces: a terminal UI and a browser client (`--web`, also reachable from other devices in the LAN)
- Graphical V6 games (Zork Zero, Arthur, Shogun, Journey) with pictures: in the terminal via Sixel
  (or coloured half-blocks on request), in the browser on a canvas
- Sound effects from Blorb resource files (e.g. The Lurking Horror)
- Save/restore in the standard Quetzal format, compatible with Frotz; undo
- Pixel-art picture scalers, colour themes, English and German UI

## Screenshots

V6 games with graphics in the terminal (Windows Terminal, Sixel):

| Zork Zero | Arthur | Journey |
|---|---|---|
| ![Zork Zero in the terminal](docs/screenshots/terminal-zorkzero.png) | ![Arthur title picture in the terminal](docs/screenshots/terminal-arthur.png) | ![Journey in the terminal](docs/screenshots/terminal-journey.png) |

The same games in the browser (`--web`, canvas with proportional font):

![Zork Zero in the web interface](docs/screenshots/web-zorkzero.png)

Text games with different colour themes (`--theme <name>` or `"theme"` in `config.json`; also `default`, `dark`, `solarized`), here Starcross:

| infocom | amber |
|---|---|
| ![Theme infocom](docs/screenshots/theme-infocom.png) | ![Theme amber](docs/screenshots/theme-amber.png) |
| **green** | **paper** |
| ![Theme green](docs/screenshots/theme-green.png) | ![Theme paper](docs/screenshots/theme-paper.png) |

## Supported game formats

| Z-Machine version | File extension | Examples | Notes |
|---|---|---|---|
| 3 | `.z3` | Zork I-III, Hitchhiker's Guide | |
| 4 | `.z4` | A Mind Forever Voyaging, Trinity | |
| 5 | `.z5` | Beyond Zork, Sherlock, most Inform games | |
| 6 | `.z6` | Zork Zero, Arthur, Shogun, Journey | pictures need the matching `.blb` file |
| 8 | `.z8` | large Inform games | |

Not supported: versions 1, 2 and 7, and Blorb containers that embed the story file (`.zblorb`).
Use the plain story file instead.

**Resource files:** pictures and sounds are read from a Blorb file with the same name as the story
file and the extension `.blb`, placed next to it (e.g. `ZorkZero.z6` + `ZorkZero.blb`). Without it,
V6 games run without pictures and sound effects are silent.

## Installation
- **Windows:** MSI installer (installs to `C:\Program Files\Skald\`, with Start menu and desktop
  shortcuts for Skald and Skald Web; every user may copy games into its `GAME` folder), or the
  self-contained `Skald.exe` (no .NET installation needed)
- **Linux:** AppImage (needs the ICU library, package `libicu`, which most desktop distributions include)

Building it yourself (Windows, .NET 10 SDK): `.\build.ps1` publishes the self-contained `Skald.exe`
to `publish\` and builds the MSI and the AppImage into `release\`. The AppImage step runs in WSL
(the distribution needs the `file` package); `-SkipAppImage` builds the Windows parts only. On Linux,
`installer/build-appimage.sh` builds the AppImage directly.

## Folders
Skald uses three folders next to the executable (or in the current directory, if it already contains
`GAME` or `DATA`). As an AppImage, they live in `~/.config/Skald/`. If a folder cannot be written
next to the executable (for example in `C:\Program Files\Skald\` without admin rights), Skald uses
`%APPDATA%\Skald\<folder>` instead (Linux: `~/.config/Skald/<folder>`). After an MSI installation,
games are therefore in the install folder, saved games and settings per user in `%APPDATA%\Skald`.

| Folder | Content |
|---|---|
| `GAME` | Your story files and their `.blb` resource files. Skald lists every story found here. |
| `SAVE` | Saved games (`<game>_<slot>.qzl`) |
| `DATA` | `config.json` and other settings |

Skald does not ship any games. Copy the story files you own into `GAME`.

## Terminal
- Pictures need a terminal with Sixel support, e.g. **Windows Terminal**. On Windows, Skald
  relaunches itself in Windows Terminal if the current console has no Sixel support (disable with
  `--no-restart`). Without Sixel, V6 games start in text mode; `--graphics halfBlock` draws the
  pictures with coloured half-block characters instead.
- A larger window gives larger pictures; set the window size before starting a game.
- `save` / `restore` ask for a slot name; Up/Down cycles through the existing saves.

## Web interface
Start with `Skald --web`, then open `http://localhost:5000/play` (the console shows the address,
including the LAN address for other devices). Choose a game and play with the keyboard; the toolbar
offers save, restore, restart and settings (font size, theme, language, picture scaler).
Sound is played on the computer running Skald, not in the browser.

## Usage

```
Skald [options]

  --story <file>      Terminal mode: start a story directly, skipping the menu
                      (file name inside the GAME folder, or a path)
  --web               Run the web interface instead of the terminal UI
  --port <number>     Web server port (default 5000; a free port is used if it is busy)
  --lang <code>       UI language: en, de (default: system language)
  --theme <name>      default, dark, infocom, amber, green, paper, solarized
  --graphics <mode>   Terminal picture rendering: auto, sixel, halfBlock
  --scaler <name>     Pixel-art picture scaler (terminal and web):
                      off, scale2x, mmpx, scalefx, depixel, hqx, xbrz
  --no-restart        Do not relaunch in Windows Terminal when Sixel is unavailable
  -h, --help, -?      Show the help
```

Command-line options override `config.json` for the current run only.

## Third-party licenses

Picture scaling uses the [SharpScaler](https://github.com/feuster/SharpScaler) library. Its xBRZ part (a port of Zenju's xBRZ) is licensed under the GPLv3, so Skald binaries that include it are distributed under GPLv3-compatible terms. Details: [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md).

## License

[MIT](LICENSE), Copyright © 2026 Alexander Feuster

## Note on the use of AI (voluntary)

Parts of this project (source code, tests and documentation) were created with the assistance of the AI language model Claude by Anthropic (Claude Opus 5.5, model ID `claude-opus-5-5`, used via Claude Code).