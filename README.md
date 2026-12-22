![Skald - Interactive Fiction Interpreter](assets/banner_animated.png)

# Skald

[![CI](https://github.com/feuster/Skald/actions/workflows/ci.yml/badge.svg?branch=main)](https://github.com/feuster/Skald/actions/workflows/ci.yml)
[![Release](https://img.shields.io/github/v/release/feuster/Skald)](https://github.com/feuster/Skald/releases)
[![Source: MIT](https://img.shields.io/badge/source-MIT-blue)](LICENSE)
[![Binaries: GPL-3.0-or-later](https://img.shields.io/badge/binaries-GPL--3.0--or--later-blue)](LICENSING.md)
![.NET](https://img.shields.io/badge/.NET-10.0-512BD4)
![Platform](https://img.shields.io/badge/platform-win--x64%20%7C%20linux--x64-lightgrey)

Skald Interactive Fiction Interpreter. Supported engines: Z-Machine (Standard 1.1, versions 3-6 and 8: Infocom and Inform games), Magnetic Scrolls (including Magnetic Windows), TADS 3, Level 9, Glulx (Inform 7), Hugo and Scott Adams (ScottFree).

## Contents
- [Skald](#skald)
  - [Contents](#contents)
  - [About](#about)
  - [Features](#features)
  - [Screenshots](#screenshots)
  - [Supported game formats](#supported-game-formats)
    - [Z-Machine (Infocom, Inform)](#z-machine-infocom-inform)
    - [Magnetic Scrolls](#magnetic-scrolls)
    - [TADS 3](#tads-3)
    - [Level 9](#level-9)
    - [Glulx (Inform 7)](#glulx-inform-7)
    - [Hugo](#hugo)
    - [Scott Adams (ScottFree)](#scott-adams-scottfree)
  - [Installation](#installation)
  - [Folders](#folders)
    - [Providing games](#providing-games)
  - [Terminal](#terminal)
  - [Web interface](#web-interface)
  - [Usage](#usage)
  - [Third-party licenses](#third-party-licenses)
  - [License](#license)
  - [Note on the use of AI (voluntary)](#note-on-the-use-of-ai-voluntary)

## About
In the Viking Age, a skald was a court poet and storyteller who kept sagas, heroic deeds, and history alive through oral
tradition - long before any of it was written down. Like its namesake, Skald reads stories crafted by others and brings
them to life on screen. The name also pays quiet tribute to Infocom's interactive text adventures, works of craft that
deserve to be heard again.

<p align="right"><a href="#contents">Back to Contents</a></p>

## Features
- Plays Infocom games and modern Inform games for the Z-Machine
- Plays the Magnetic Scrolls adventures (The Pawn, The Guild of Thieves, Jinxter, Corruption, Fish!, Myth,
  Wonderland and the Magnetic Windows editions) with their pictures and built-in hints
- Plays TADS 3 games (adv3 and adv3Lite) with status line banners, pictures, links and layered music
- Plays Glulx games (Inform 7 `.gblorb` / `.ulx`) as text with status line, cover picture and slot-based saving
- Plays Hugo games (`.hex`, formats 2.2 to 3.1) with windows, colours, pictures, sounds, music and video
- Plays Scott Adams (ScottFree) games (`.dat`): his adventures and others in that format, text only
- Plays Level 9 adventures (A-code v1-v4, from Colossal Adventure to Knight Orc and later) with their line-drawn
  and bitmap pictures
- Two interfaces: a terminal UI and a browser client (`--web`, also reachable from other devices in the LAN)
- Graphical V6 games (Zork Zero, Arthur, Shogun, Journey) with pictures: in the terminal via Sixel
  (or coloured half-blocks on request), in the browser on a canvas
- Sound effects from Blorb resource files (e.g. The Lurking Horror)
- Save/restore in the standard Quetzal format for Infocom/Inform games, compatible with Frotz; undo
- Pixel-art picture scalers, colour themes, English and German UI

<p align="right"><a href="#contents">Back to Contents</a></p>

## Screenshots

V6 games with graphics in the terminal (Windows Terminal, Sixel):

| Zork Zero | Arthur | Journey |
|---|---|---|
| ![Zork Zero in the terminal](docs/screenshots/terminal-zorkzero.png) | ![Arthur title picture in the terminal](docs/screenshots/terminal-arthur.png) | ![Journey in the terminal](docs/screenshots/terminal-journey.png) |

The same games in the browser (`--web`, canvas with proportional font):

![Zork Zero in the web interface](docs/screenshots/web-zorkzero.png)

Magnetic Scrolls games in the terminal (room pictures inline as Sixel):

| The Pawn | Jinxter | Wonderland |
|---|---|---|
| ![The Pawn in the terminal](docs/screenshots/terminal-pawn.png) | ![Jinxter in the terminal](docs/screenshots/terminal-jinxter.png) | ![Wonderland in the terminal](docs/screenshots/terminal-wonderland.png) |

Level 9 games in the terminal (bitmap pictures of the PC editions, line drawings of the 8-bit editions):

| Gnome Ranger (PC) | Time and Magik (PC) | Red Moon (Spectrum) |
|---|---|---|
| ![Gnome Ranger in the terminal](docs/screenshots/terminal-gnomeranger.png) | ![Time and Magik in the terminal](docs/screenshots/terminal-timeandmagik.png) | ![Red Moon in the terminal](docs/screenshots/terminal-redmoon.png) |

TADS 3 in the terminal (According to Cain: status line banner, side banner picture, chapter picture in the text):

![According to Cain in the terminal](docs/screenshots/terminal-cain.png)

Glulx (Inform 7) games in the terminal (Counterfeit Monkey: status line, map in a graphics window, dimmed hint text in the game's colour; Blue Lacuna: blue keywords, italic tutorial lines):

| Counterfeit Monkey | Blue Lacuna |
|---|---|
| ![Counterfeit Monkey in the terminal](docs/screenshots/terminal-counterfeitmonkey.png) | ![Blue Lacuna in the terminal](docs/screenshots/terminal-bluelacuna.png) |

Hugo games in the terminal (Guilty Bastards: status line and room picture in a window at the top, game colours; Tripkey: video clip in the text flow):

| Guilty Bastards | Tripkey |
|---|---|
| ![Guilty Bastards in the terminal](docs/screenshots/terminal-guiltybastards.png) | ![Tripkey video in the terminal](docs/screenshots/terminal-tripkey.png) |

A Scott Adams (ScottFree) game in the terminal (Adventureland: room view in the window at the top):

![Adventureland in the terminal](docs/screenshots/terminal-scottadams.png)

Game selection in the browser with the title pictures (`<story>.png` next to the story file):

![Game carousel in the web interface](docs/screenshots/web-carousel.png)

Text games with different colour themes (`--theme <name>` or `"theme"` in `config.json`; also `default`, `dark`, `solarized`), here Starcross:

| infocom | amber |
|---|---|
| ![Theme infocom](docs/screenshots/theme-infocom.png) | ![Theme amber](docs/screenshots/theme-amber.png) |
| **green** | **paper** |
| ![Theme green](docs/screenshots/theme-green.png) | ![Theme paper](docs/screenshots/theme-paper.png) |

<p align="right"><a href="#contents">Back to Contents</a></p>

## Supported game formats

### Z-Machine (Infocom, Inform)

Infocom's games and modern Inform games, played by Skald's own Z-Machine (Standard 1.1).

| Z-Machine version | File extension | Examples | Notes |
|---|---|---|---|
| 3 | `.z3` | Zork I-III, Hitchhiker's Guide | |
| 4 | `.z4` | A Mind Forever Voyaging, Trinity | |
| 5 | `.z5` | Beyond Zork, Sherlock, most Inform games | |
| 6 | `.z6` | Zork Zero, Arthur, Shogun, Journey | pictures need the matching `.blb` file |
| 8 | `.z8` | large Inform games | |

Not supported: versions 1, 2 and 7. Blorb containers with a Z-Machine story (`.zblorb`, e.g. Inform 7 releases) are
played directly; the file also supplies the pictures and sounds. Glulx games are described in their own section below.

**Resource files:** pictures and sounds are read from a Blorb file with the same name as the story
file and the extension `.blb`, placed next to it (e.g. `ZorkZero.z6` + `ZorkZero.blb`). Without it,
V6 games run without pictures and sound effects are silent.

<p align="right"><a href="#contents">Back to Contents</a></p>

### Magnetic Scrolls

Graphic adventures from 1985-1991, played by a C# port of the [Magnetic](https://github.com/DavidKinder/Magnetic)
interpreter (GPL-licensed, see *License*).

| File | Purpose |
|---|---|
| `<name>.mag` | story file (required) |
| `<name>.gfx` | pictures (optional) |
| `<name>.hnt` | hints of the Magnetic Windows editions (optional) |
| `<name>.snd` | music (optional; only Wonderland, played by a small built-in synthesizer) |

Supported: The Pawn, The Guild of Thieves, Jinxter, Corruption, Fish!, Myth, Wonderland and the Magnetic Windows
editions.
- **Pictures:** in the text flow, in the terminal via Sixel, in the browser as images. Pictures are on from the start, also in the Magnetic Windows editions (where the game itself
  starts with them off); `graphics` switches them off and on again.
- **Hints:** the game's own hint menu (Magnetic Windows `.hnt`), shown as text.
- **Saving:** SAVE/RESTORE inside the game opens Skald's slot dialog; saves go to `SAVE/<game>_<name>.msav`.
  The game's own "(y/n)" confirmation is answered by the dialog.
- **Undo:** the game's `undo` command.
- **Game info:** title, version and original system are read from the story file and shown with the title
  picture.
- **Animations and music:** animated pictures of the Magnetic Windows editions play in place; Wonderland's music and the title music (`<name>.mp3` next to the story file) play in terminal and browser.

<p align="right"><a href="#contents">Back to Contents</a></p>

### Glulx (Inform 7)

Glulx games (`.ulx`, or `.gblorb` Blorb files with a Glulx story, the usual Inform 7 output) run on Skald's own Glulx
virtual machine with a Glk layer (Glulx 3.1.3, Glk 0.7.6; written from the published specifications, MIT).

- **Screen:** buffer windows are the text area, the first text grid window (status line, menus) is drawn at the top.
  The cover picture of a `.gblorb` is shown on the game card and before the start in the terminal, with title, author and
  headline from the Blorb's iFiction record. Pictures of the game (graphics windows, e.g. the map of Counterfeit Monkey,
  and pictures in the text) are shown in the text flow before the prompt: Sixel in the terminal, an image in the web client.
- **Saving:** SAVE/RESTORE inside the game opens Skald's slot dialog; saves go to `SAVE/<game>_<slot>.glksav`.
  UNDO and RESTART are the game's own; the web restart button types RESTART.
- **Tested:** Glulxercise (all 62 tests pass), Blue Lacuna, Counterfeit Monkey, Superluminal Vagrant Twin.
- **Colours, sound, links:** text and background colours set by the game (Blue Lacuna) are shown; sound channels play the
  Blorb sounds (not yet tried with a real game); hyperlinks are clickable in the web client only.
- **Windows and pictures:** text grid windows beside or below the text sit at their place; pictures aligned to a margin
  float beside the text (the terminal wraps the text next to a Sixel picture, the web client uses CSS floats), flow breaks
  end that. Mouse clicks in grid windows (terminal and web) and graphics windows (web) reach the game.
- **Not yet:** further text buffer windows are shown as plain scrolling text blocks; mouse clicks on graphics windows in
  the terminal.

<p align="right"><a href="#contents">Back to Contents</a></p>

### Hugo

Games of Kent Tessman's Hugo system (`.hex`, game formats 2.2 to 3.1) run on Skald's own engine, written from
*The Hugo Book* and black-box comparison with the Hugo compiler and engine (no engine source read; MIT).

- **Files:** `<name>.hex` plus the game's resource files (pictures, sounds), all in the same folder. Two free games come with the repository in `GAME/Hugo`.
- **Screen:** text windows at the top of the screen, colours and styles. Pictures are shown in the text flow (Sixel in the
  terminal, images in the web client), also those a game draws into a window.
- **Sound:** WAV, MIDI (mono), XM/S3M/MOD music (stereo) and (Windows terminal, web) MP3. **Video:** AVI with Cinepak, without
  sound (terminal with Sixel, web). **Not supported:** other video codecs, format 1 games.
- **Saving:** SAVE/RESTORE open Skald's slot dialog; saves go to `SAVE/<game>_<slot>.hugosav`. UNDO and RESTART work.
  Saves are not compatible with other Hugo interpreters.
- **Limits:** format 1 games are rejected; video clips play once (no loop or background playback); command recording
  and playback are not supported.

<p align="right"><a href="#contents">Back to Contents</a></p>

### Scott Adams (ScottFree)

The adventures of Scott Adams and others in the text format of ScottFree (`.dat`), such as Brian Howarth's Mysterious
Adventures, run on Skald's own engine (MIT), written from the format description that comes with ScottFree and from
black-box comparison with that program (its engine code was not read; see [docs/Scott-Plan.md](docs/Scott-Plan.md)).

- **Files:** one `<name>.dat` per game. Skald recognises the format by its content, other `.dat` files are ignored.
  No games come with Skald: they may be played, but not passed on.
- **Screen:** the room view stays in a window at the top. Messages are the "I'm" wording of ScottFree.
- **Saving:** SAVE (or the game's own save command) and RESTORE open Skald's slot dialog; saves go to
  `SAVE/<game>_<slot>.scsav`. They are not compatible with other interpreters.
- **Not supported:** the pictures of the SAGA versions, binary databases of home computer releases.

<p align="right"><a href="#contents">Back to Contents</a></p>

### TADS 3

Games written with TADS 3 (`.t3`), played by Skald's own T3 virtual machine (written from the published
T3 specification, MIT). TADS 2 games (`.gam`) are not supported.

| File | Purpose |
|---|---|
| `<name>.t3` | story file with its pictures and sounds (required) |
| `<name>.3r0` … `.3r9` | external resource bundles (only if the game comes with them) |

Tested: According to Cain, Return to Ditch Day, Koustrea's Contentment, The Elysium Enigma, Gun Mute, Under the Cognomen of Edgar Allan Poe, The Devil in the Details, Blighted Isle, Prince Quisborne, Get Corn, Space Shooter (games written with both the adv3 and the adv3Lite library).
- **Screen:** banners (status line with room and exits, side pictures, text grids) and the HTML subset of the
  games: bold/italic, colours, tables, pictures (`<img>`) and links (clickable in the browser).
- **Sound:** Ogg Vorbis, WAV and MP3 in layers (music, ambience, effects) with the game's queueing, fades
  and crossfades; fades in the terminal on Windows only.
- **Saving:** SAVE/RESTORE inside the game opens Skald's slot dialog; saves go to `SAVE/<game>_<slot>.t3sav`
  (Skald's own format, not compatible with other TADS interpreters). UNDO and RESTART are the game's own;
  the web restart button types RESTART.
- WebUI games (e.g. the WebUI edition of The Elysium Enigma) run their own small web server: the terminal opens them in your browser, the web version in a new tab (keep the Skald page open).
- **Not yet:** MIDI music in the browser (the terminal renders it with the built-in synthesizer), network requests from games, `<body>` colours, styles inside data tables, real-time input timeouts, TADS 2.

<p align="right"><a href="#contents">Back to Contents</a></p>

### Level 9

Text adventures by Level 9 Computing (1983-1991, A-code versions 1-4), played by a C# port of the
[Level9](https://github.com/DavidKinder/Level9) interpreter (GPL-2.0-or-later). The game data has no fixed name,
so Skald recognises it by the file extension:

| File | Purpose |
|---|---|
| `<name>.l9` | game data, renamed (e.g. `gamedata.dat` of the Amiga/ST/PC editions, the BBC/C64 data files) |
| `<name>.sna` | ZX Spectrum snapshot containing the game |
| `gamedat1.dat` | first part of the PC editions of the V4 games (Knight Orc and later; the folder name is the game name) |

Tested with the scripts of the Level9 test suite (Colossal Adventure, Adventure Quest, Dungeon Adventure, Lords of Time, Snowball, Return to Eden).
- **Saving:** SAVE/RESTORE inside the game opens Skald's slot dialog; saves go to `SAVE/<game>_<slot>.l9sav`.
- **Pictures:** line drawings (picture file next to the game data as `<name>.pic`, e.g. `picture.dat` of the Amiga editions), in the terminal via Sixel, in the browser as images. Tested with Jewels of Darkness (Amiga) and Silicon Dreams (Amstrad CPC), whose files were taken from the disk images.
- **Bitmap pictures** of the V4 games (Knight Orc and later): picture files next to the game data as on the disks (PC `1.pic`, `2.pic` ..., Amiga/ST/Mac files without extension, C64/BBC `picN`, CPC `allpics.pic`, ST `N.squ`); a picture the game draws again unchanged is not shown twice. Tested with Knight Orc (PC); the other formats are ported from Level9 but untested.
- **Not yet:** switching to the next part of a game split over several files is untested, disk/tape images directly (`.adf`, `.dsk`, `.d64`, `.cas`: extract the files first).

<p align="right"><a href="#contents">Back to Contents</a></p>

## Installation
- **Windows:** MSI installer (installs to `C:\Program Files\Skald\`, with Start menu and desktop
  shortcuts for Skald and Skald Web; every user may copy games into its `GAME` folder), or the
  self-contained `Skald.exe` (no .NET installation needed)
- **Linux:** AppImage (no extra libraries needed; built with .NET invariant globalization, so `libicu` is not required)

Building it yourself (Windows, .NET 10 SDK): `.\build.ps1` publishes the self-contained `Skald.exe`
to `publish\` and builds the MSI and the AppImage into `release\`. The AppImage step runs in WSL
(the distribution needs the `file` package); `-SkipAppImage` builds the Windows parts only. On Linux,
`installer/build-appimage.sh` builds the AppImage directly.

<p align="right"><a href="#contents">Back to Contents</a></p>

## Folders
Skald uses three folders next to the executable (or in the current directory, if it already contains
`GAME` or `DATA`). As an AppImage, they live in `~/.config/Skald/`. If a folder cannot be written
next to the executable (for example in `C:\Program Files\Skald\` without admin rights), Skald uses
`%APPDATA%\Skald\<folder>` instead (Linux: `~/.config/Skald/<folder>`). After an MSI installation,
games are therefore in the install folder, saved games and settings per user in `%APPDATA%\Skald`.

| Folder | Content |
|---|---|
| `GAME` | Your story files with their companion files, also in subfolders. Skald lists every story found here. |
| `SAVE` | Saved games (`<game>_<slot>.qzl`, Magnetic Scrolls `<game>_<name>.msav`, TADS 3 `<game>_<slot>.t3sav`, Level 9 `<game>_<slot>.l9sav`) and TADS 3 settings (`tads-settings.txt`) |
| `DATA` | `config.json` and other settings |

Skald does not ship any games. Copy the story files you own into `GAME`. To open the folder from Skald: in the terminal game selection choose `[Open GAME folder]` (first entry of the list; the last one, `<- Back`, returns to the main menu), in the browser game selection click the folder button at the top right (only from a browser on the computer Skald runs on; new games appear when you return to the browser window).

Disk images and archives can be put into `GAME` as they are: in the terminal game selection choose
`[Unpack disk images and archives]`, in the browser game selection the box button at the top right (only from a
browser on the computer Skald runs on). Skald reads ZIP, GZIP, Amiga `.adf`, C64 `.d64`, Amstrad CPC `.dsk`,
Apple II `.dsk`/`.do`, Atari 8-bit `.atr` (two-sided games: keep `... Side A` and `... Side B` together), BBC Micro
`.ssd` and raw disks (`.st`, `.img`, Mac `.dsk`), also images inside a ZIP. Blorb files with a Z-Machine story
(`.zblorb`) inside archives are split into the story and a `.blb` with its pictures and sounds (a loose `.zblorb` in `GAME` is played as it is). It writes the files to
`GAME/_extracted/<image>/` and reports the games it found (Z-Machine, Magnetic Scrolls, TADS 3, Level 9; Infocom
stories also straight from the disk tracks, without a file system); they then appear in the game list, Level 9
line-drawn pictures included. A game that is already in `GAME` is not unpacked again: Z-Machine games count as the
same when version, release, serial number and checksum match (another release or serial is another game), all
other games when the files are identical. The originals are not changed.
Not read: tapes (`.cas`, `.tap`, `.tzx`) and other disk formats; copy-protected or packed games (some cracked
releases) contain no game data Skald can find.
To do this by itself, turn on "Auto-unpack images" in the terminal settings (`"autoExtractImages": true` in
`config.json`, off by default): whenever the game list is shown (terminal and browser), Skald then unpacks images
that are new or changed since the last time (`GAME/_extracted/.done` remembers them; delete `_extracted` to start
over).

<p align="right"><a href="#contents">Back to Contents</a></p>

### Providing games

Put each game into `GAME`, either directly or in any subfolder (Skald searches all subfolders, for
all supported engines alike; folders named `__MACOSX` or starting with `.` are ignored). Companion files must sit next to the story file and share its name:

| File | Purpose |
|---|---|
| `<name>.z3` … `.z8`, `<name>.mag`, `<name>.t3`, `<name>.l9`, `<name>.sna`, `gamedat1.dat`, `<name>.hex`, `<name>.dat` (Scott Adams / ScottFree) | the story file (required; Level 9 details: [Level 9](#level-9)) |
| `<name>.blb` | Z-Machine pictures and sounds (V6 games need it for pictures) |
| `<name>.gfx`, `.hnt`, `.snd` | Magnetic Scrolls pictures, hints, music |
| `<name>.3r0` … `.3r9` | TADS 3 external resources (only if the game has them) |
| `<name>.pic`, `1.pic` … | Level 9 line-drawn pictures (same name) or bitmap pictures of the V4 games (file names as on the disks) |
| `<name>.png` | optional title picture (PNG only; other formats such as `.jpg` or `.gif` are ignored): shown before the game starts in the terminal (Sixel) and in the web game selection, together with the game title and release |

Example layout:

```
GAME/
  Infocom/
    zork1.z3
    ZorkZero.z6
    ZorkZero.blb
  MagneticScrolls/
    pawnall/
      pawn.mag
      pawn.gfx
      pawn.png
    guildmwall/
      cguild.mag
      cguild.gfx
      cguild.hnt
```

The terminal menu shows the path below `GAME` (e.g. `Infocom/zork1.z3`); in the web interface the game
id is that path without the extension (`Infocom/zork1`). In the terminal, `--story` accepts the same
relative path or a full path. Saved games always use the plain file name, so moving a game into a
subfolder keeps its saves.

<p align="right"><a href="#contents">Back to Contents</a></p>

## Terminal
- Pictures need a terminal with Sixel support, e.g. **Windows Terminal**. On Windows, Skald
  relaunches itself in Windows Terminal if the current console has no Sixel support (disable with
  `--no-restart`). Without Sixel, V6 games start in text mode; `--graphics halfBlock` draws the
  pictures with coloured half-block characters instead.
- A larger window gives larger pictures; set the window size before starting a game.
- `save` / `restore` ask for a slot name; Up/Down cycles through the existing saves.

Notes for individual games (keys, quirks): [docs/GAMES.md](docs/GAMES.md).

<p align="right"><a href="#contents">Back to Contents</a></p>

## Web interface
Start with `Skald --web`, then open `http://localhost:5000/play` (the console shows the address,
including the LAN address for other devices). Choose a game and play with the keyboard; the toolbar
offers save, restore, restart and settings (font size, theme, language, picture scaler).
Sound is played in the browser (HTML5 audio), so it is also heard on another computer or phone.

The server also offers a small HTTP API (all `GET`): `/games` (game ids), `/cover?game=<id>` (title
picture), `/gameinfo?game=<id>` (title and release), `/saves` (all saved games) and `/saves/<game>` (slots of one game), `/about`,
`/strings?lang=de` (UI texts) and `/ws` (WebSocket game session). Details: `docs/REFERENCE.md`, section 11.

<p align="right"><a href="#contents">Back to Contents</a></p>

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

<p align="right"><a href="#contents">Back to Contents</a></p>

## Third-party licenses

Picture scaling uses the [SharpScaler](https://github.com/feuster/SharpScaler) library. Its xBRZ part (a port of Zenju's xBRZ) is licensed under the GPLv3, so Skald binaries that include it are distributed under GPLv3-compatible terms. Details: [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md).

<p align="right"><a href="#contents">Back to Contents</a></p>

## License

Skald's own source code: [MIT](LICENSE), Copyright © 2026 Alexander Feuster.

The Magnetic Scrolls module (`src/Skald.Magnetic`, a port of the [Magnetic](https://github.com/DavidKinder/Magnetic) interpreter) and the Level 9 module (`src/Skald.Level9`, a port of [Level9](https://github.com/DavidKinder/Level9)) are GPL-2.0-or-later, the xBRZ scaler GPL-3.0. Therefore **Skald binaries and setups are distributed under [GPL-3.0-or-later](COPYING)**; the setups contain the licence files. Details: [LICENSING.md](LICENSING.md).

<p align="right"><a href="#contents">Back to Contents</a></p>

## Note on the use of AI (voluntary)

Parts of this project (source code, tests and documentation) were created with the assistance of AI language models:

- **Claude Opus 5.5** by Anthropic (model ID `claude-opus-5-5`), via Claude Code: the main model for most of the development
- **Claude Sonnet 5.5** by Anthropic (model ID `claude-sonnet-5-5`), via Claude Code: later work, including the documentation clean-up and the 1.6.0 release
- **Claude Sonnet 5.6** by Anthropic (model ID `claude-sonnet-5-6`), via Claude Code: completion of the Hugo engine (music, video, format 2.2, stereo, tests, documentation), the 1.7.0 release and the Scott Adams (ScottFree) engine
- **Qwen3** (a local Ollama model `qwen3-dotnet10`, Qwen3 Coder 30B MoE, Q4_K_M), only as an advisor for code reviews and error analysis; it did not change any project files

<p align="right"><a href="#contents">Back to Contents</a></p>
