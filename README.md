![Skald - Interactive Fiction Interpreter](assets/banner_animated.png)

# Skald

[![CI](https://github.com/feuster/Skald/actions/workflows/ci.yml/badge.svg?branch=main)](https://github.com/feuster/Skald/actions/workflows/ci.yml)
[![Release](https://img.shields.io/github/v/release/feuster/Skald)](https://github.com/feuster/Skald/releases)
[![Source: MIT](https://img.shields.io/badge/source-MIT-blue)](LICENSE)
[![Binaries: GPL-3.0-or-later](https://img.shields.io/badge/binaries-GPL--3.0--or--later-blue)](LICENSING.md)
![.NET](https://img.shields.io/badge/.NET-10.0-512BD4)
![Platform](https://img.shields.io/badge/platform-win--x64%20%7C%20linux--x64-lightgrey)

Skald Interactive Fiction Interpreter. Supported engines: Z-Machine (Standard 1.1, versions 3-6 and 8: Infocom and Inform games), Magnetic Scrolls (including Magnetic Windows), TADS 3, Level 9 and Glulx (Inform 7).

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

## Features
- Plays Infocom games and modern Inform games for the Z-Machine
- Plays the Magnetic Scrolls adventures (The Pawn, The Guild of Thieves, Jinxter, Corruption, Fish!, Myth,
  Wonderland and the Magnetic Windows editions) with their pictures and built-in hints
- Plays TADS 3 games (adv3 and adv3Lite) with status line banners, pictures, links and layered music
- Plays Glulx games (Inform 7 `.gblorb` / `.ulx`) as text with status line, cover picture and slot-based saving
- Plays Level 9 adventures (A-code v1-v4, from Colossal Adventure to Knight Orc and later) with their line-drawn
  and bitmap pictures
- Two interfaces: a terminal UI and a browser client (`--web`, also reachable from other devices in the LAN)
- Graphical V6 games (Zork Zero, Arthur, Shogun, Journey) with pictures: in the terminal via Sixel
  (or coloured half-blocks on request), in the browser on a canvas
- Sound effects from Blorb resource files (e.g. The Lurking Horror)
- Save/restore in the standard Quetzal format for Infocom/Inform games, compatible with Frotz; undo
- Pixel-art picture scalers, colour themes, English and German UI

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

Game selection in the browser with the title pictures (`<story>.png` next to the story file):

![Game carousel in the web interface](docs/screenshots/web-carousel.png)

Text games with different colour themes (`--theme <name>` or `"theme"` in `config.json`; also `default`, `dark`, `solarized`), here Starcross:

| infocom | amber |
|---|---|
| ![Theme infocom](docs/screenshots/theme-infocom.png) | ![Theme amber](docs/screenshots/theme-amber.png) |
| **green** | **paper** |
| ![Theme green](docs/screenshots/theme-green.png) | ![Theme paper](docs/screenshots/theme-paper.png) |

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
